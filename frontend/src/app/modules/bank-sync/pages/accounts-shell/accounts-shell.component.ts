import {ChangeDetectionStrategy, Component, inject, ViewContainerRef} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {RouterOutlet} from '@angular/router';
import {CmnDialogService, CmnPageActionsService} from '@lifekit-hq/ui';

import {ACCOUNTS_CONNECT_ACTION} from '../../../../shared/constants/page-actions/page-actions.constants';
import {ConnectModalComponent} from '../../components/connect-modal/connect-modal.component';
import {AccountsStore} from '../../store/accounts/accounts.store';
import {ConnectStore} from '../../store/connect/connect.store';

// Both stores live on the shell so the Connect action in the top bar and the routed page
// share one instance: the connect forms reload the accounts store they find above them. The routed
// list owns the page itself, since a split page's detail blocks must be its own content. The app frame
// stretches only its direct child, so the shell is a column the list's page fills in turn: its list then
// scrolls on its own on a phone too.
@Component({
  selector: 'fns-accounts-shell',
  imports: [RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'flex flex-col md:h-full'},
  providers: [AccountsStore, ConnectStore],
  template: `
    <!-- eslint-disable-next-line lifekit/page-root -- a route host: the routed Accounts list is the page. -->
    <router-outlet />
  `,
})
export class AccountsShellComponent {
  private readonly dialog = inject(CmnDialogService);
  private readonly viewContainerRef = inject(ViewContainerRef);
  private readonly connectStore = inject(ConnectStore);

  constructor() {
    inject(CmnPageActionsService)
      .on(ACCOUNTS_CONNECT_ACTION)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.connectAccount());
  }

  public connectAccount(): void {
    this.connectStore.openModal();
    this.dialog.open(ConnectModalComponent, {
      title: 'Connect account',
      size: 'md',
      phone: 'full-screen',
      viewContainerRef: this.viewContainerRef,
    });
  }
}
