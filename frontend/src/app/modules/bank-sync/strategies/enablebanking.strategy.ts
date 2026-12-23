import {DOCUMENT} from '@angular/common';
import {inject, Injectable, type Type} from '@angular/core';
import {map, type Observable} from 'rxjs';

import {type Provider} from '../../../shared/models/provider/provider.model';
import {EnableBankingFormComponent} from '../components/connect-modal/enablebanking-form.component';
import {BankSyncService} from '../services/bank-sync.service';
import {type ConnectOutcome, type ConnectStrategy} from './connect-strategy';

@Injectable({providedIn: 'root'})
export class EnableBankingConnectStrategy implements ConnectStrategy {
  private readonly bankSync = inject(BankSyncService);
  private readonly document = inject(DOCUMENT);

  public readonly slug: Provider = 'enablebanking';
  public readonly formComponent: Type<unknown> = EnableBankingFormComponent;

  public submit(): Observable<ConnectOutcome> {
    return this.bankSync.beginEnableBankingConnect().pipe(
      map(response => {
        // The backend callback bounces the browser back to /accounts/list once the consent is approved.
        this.document.location.assign(response.link);
        return {
          successCode: 'POLLING' as const,
          count: 0,
          institutionType: 'bank' as const,
        };
      })
    );
  }
}
