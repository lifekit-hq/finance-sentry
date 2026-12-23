import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {AlertComponent, ButtonComponent, DialogActionsComponent} from '@lifekit-hq/ui';

import {ConnectStore} from '../../store/connect/connect.store';
import {CONNECT_STRATEGY} from '../../strategies/connect-strategy.token';

@Component({
  selector: 'fns-enablebanking-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AlertComponent, ButtonComponent, DialogActionsComponent],
  templateUrl: './enablebanking-form.component.html',
})
export class EnableBankingFormComponent {
  private readonly strategy = inject(CONNECT_STRATEGY);

  public readonly store = inject(ConnectStore);

  public connect(): void {
    this.store.connect({strategy: this.strategy, payload: null});
  }

  public back(): void {
    this.store.setModalStep('provider-picker');
  }
}
