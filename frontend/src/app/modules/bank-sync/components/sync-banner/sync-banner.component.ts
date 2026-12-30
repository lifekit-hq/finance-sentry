import {ChangeDetectionStrategy, Component, computed, inject} from '@angular/core';
import {Router} from '@angular/router';
import {AlertComponent, ButtonComponent} from '@lifekit-hq/ui';

import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {SyncBannerStore} from '../../store/sync-banner/sync-banner.store';

/**
 * Home's banner: the connections that stopped and only the owner can bring back, said once, with the one
 * step that fixes them. One stopped connection opens its own reconnect flow on Accounts; several open Accounts.
 */
@Component({
  selector: 'fns-sync-banner',
  imports: [AlertComponent, ButtonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (store.title(); as title) {
      <cmn-alert [title]="title" variant="warning" data-testid="sync-banner">
        <p class="text-cmn-sm text-text-secondary">{{ store.detail() }}</p>
        <cmn-button
          (clicked)="open()"
          class="mt-cmn-3 inline-block"
          size="sm"
          data-testid="sync-banner-action"
          >{{ actionLabel() }}</cmn-button
        >
      </cmn-alert>
    }
  `,
})
export class SyncBannerComponent {
  private readonly router = inject(Router);

  public readonly store = inject(SyncBannerStore);
  public readonly actionLabel = computed(() =>
    this.store.stopped().length === 1 ? 'Reconnect' : 'Open accounts'
  );

  public open(): void {
    const [only, ...rest] = this.store.stopped();
    void this.router.navigate([AppRoute.AccountsList], {
      queryParams: only && rest.length === 0 ? {reconnect: only.provider} : {},
    });
  }
}
