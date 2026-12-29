import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {CMN_DRAWER_DATA, CmnDrawerRef} from '@lifekit-hq/ui';

import {type GlobalTransactionDto} from '../../models/transaction/transaction.model';
import {TransactionDetailComponent} from '../transaction-detail/transaction-detail.component';

@Component({
  selector: 'fns-transaction-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TransactionDetailComponent],
  template: '<fns-transaction-detail [tx]="tx" (navigated)="drawerRef.close()" />',
})
export class TransactionDrawerComponent {
  public readonly tx = inject<GlobalTransactionDto>(CMN_DRAWER_DATA);
  public readonly drawerRef = inject(CmnDrawerRef);
}
