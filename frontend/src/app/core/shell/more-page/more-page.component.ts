import {ChangeDetectionStrategy, Component, computed, inject} from '@angular/core';
import {
  CmnWhatsNewService,
  type MenuItem,
  MorePageComponent as MorePageKitComponent,
  type NavItem,
} from '@lifekit-hq/ui';

import {AppRoute} from '../../../shared/enums/app-route/app-route.enum';
import {PHONE_TAB_ROUTES} from '../app-shell.constants';
import {ShellChromeService} from '../services/shell-chrome.service';
import {MoreFactsStore} from '../store/more-facts.store';

/**
 * The phone More tab: the nav items past the tabs, each with one fact under its name, then the
 * account (Settings, What's new, Sign out) and the version. The layout is `cmn-more-page`; this binds
 * it to the same nav and account the shell shows, reads the facts afresh on each visit and handles
 * the items the app owns.
 */
@Component({
  selector: 'fns-more-page',
  imports: [MorePageKitComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <cmn-more-page
      [items]="navItems()"
      [tabRoutes]="tabRoutes"
      [account]="account()"
      [versionLabel]="versionLabel"
      (itemSelect)="select($event)"
    />
  `,
})
export class MorePageComponent {
  private readonly chrome = inject(ShellChromeService);
  private readonly facts = inject(MoreFactsStore);

  public readonly navItems = computed<NavItem[]>(() =>
    this.chrome.navItems().map(item => ({
      ...item,
      fact: () => this.facts.byRoute()[item.route] ?? null,
    }))
  );
  public readonly account = this.chrome.account;
  public readonly tabRoutes = [...PHONE_TAB_ROUTES];
  public readonly versionLabel = `v${inject(CmnWhatsNewService).version}`;

  constructor() {
    this.facts.load(this.chrome.isPermitted(AppRoute.LedgerDecisions));
  }

  /** A route item (Settings) is a link the kit follows; Sign out and the extras are the app's. */
  public select(item: MenuItem): void {
    this.chrome.handle(item.id);
  }
}
