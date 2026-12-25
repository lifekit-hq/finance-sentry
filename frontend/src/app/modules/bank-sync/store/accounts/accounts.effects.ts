import {inject} from '@angular/core';
import {extractErrorCode} from '@lifekit-hq/core';
import {type Nullable, ToastService} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {catchError, EMPTY, exhaustMap, forkJoin, of, pipe, switchMap, tap} from 'rxjs';

import {type WealthSummaryResponse} from '../../../../shared/models/wealth/wealth.model';
import {type BankAccount} from '../../models/bank-account/bank-account.model';
import {type BankLinkReturn} from '../../models/bank-link/bank-link.model';
import {BankSyncService} from '../../services/bank-sync.service';
import {BinanceService} from '../../services/binance.service';
import {IBKRService} from '../../services/ibkr.service';
import {InzhurService} from '../../services/inzhur.service';
import {RevolutXService} from '../../services/revolut-x.service';
import {WealthService} from '../../services/wealth.service';
import {BankLinkReturnUtils} from '../../utils/bank-link-return.utils';

interface EffectsStore {
  setLoading: () => void;
  setSuccess: () => void;
  setError: (errorCode: Nullable<string>) => void;
  setSummary: (summary: WealthSummaryResponse) => void;
  setAllAccounts: (accounts: BankAccount[]) => void;
  bumpDisconnectVersion: () => void;
}

export function accountsEffects(store: EffectsStore) {
  const wealthService = inject(WealthService);
  const bankSyncService = inject(BankSyncService);
  const ibkrService = inject(IBKRService);
  const inzhurService = inject(InzhurService);
  const binanceService = inject(BinanceService);
  const revolutXService = inject(RevolutXService);
  const toast = inject(ToastService);

  const load = rxMethod<void>(
    pipe(
      tap(() => store.setLoading()),
      switchMap(() =>
        forkJoin([
          wealthService.getSummary(),
          // The closed section and the row notes are extras: a failed list leaves what was there, never the page.
          bankSyncService.getAccounts().pipe(catchError(() => of(null))),
        ]).pipe(
          tap(([summary, accounts]) => {
            store.setSummary(summary);
            if (accounts) {
              store.setAllAccounts(accounts.accounts);
            }
            store.setSuccess();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  // The bank's code works once, so a call already out is never cancelled or repeated for a second return.
  const finishBankLink = rxMethod<BankLinkReturn>(
    pipe(
      exhaustMap(({provider, code, state}) => {
        toast.show('Finishing the bank link.', 'info');
        return bankSyncService.finalizeBankLink(provider, {code, state}).pipe(
          tap(() => {
            toast.show('Bank connected. Syncing your accounts now.', 'success');
            load();
          }),
          catchError((err: unknown) => {
            const errorCode =
              extractErrorCode(err) ?? BankLinkReturnUtils.fallbackErrorCode(provider);
            toast.show(`Connection failed: ${errorCode}`, 'error');
            return EMPTY;
          })
        );
      })
    )
  );

  // A retired account counts again from the next sync; the reload shows it back in its card's group.
  const reopenAccount = rxMethod<string>(
    pipe(
      switchMap(accountId =>
        bankSyncService.reopenAccount(accountId).pipe(
          tap(() => load()),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectMonobank = rxMethod<void>(
    pipe(
      switchMap(() =>
        bankSyncService.disconnectMonobank().pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectAccount = rxMethod<string>(
    pipe(
      switchMap(accountId =>
        bankSyncService.disconnectAccount(accountId).pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectInstitution = rxMethod<{provider: string; institutionId: string}>(
    pipe(
      switchMap(({provider, institutionId}) =>
        bankSyncService.disconnectInstitution(provider, institutionId).pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectIBKR = rxMethod<void>(
    pipe(
      switchMap(() =>
        ibkrService.disconnect().pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectInzhur = rxMethod<void>(
    pipe(
      switchMap(() =>
        inzhurService.disconnect().pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectBinance = rxMethod<void>(
    pipe(
      switchMap(() =>
        binanceService.disconnect().pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  const disconnectRevolutX = rxMethod<void>(
    pipe(
      switchMap(() =>
        revolutXService.disconnect().pipe(
          tap(() => {
            store.bumpDisconnectVersion();
            load();
          }),
          catchError((err: unknown) => {
            store.setError(extractErrorCode(err));
            return EMPTY;
          })
        )
      )
    )
  );

  return {
    load,
    finishBankLink,
    reopenAccount,
    disconnectMonobank,
    disconnectAccount,
    disconnectInstitution,
    disconnectIBKR,
    disconnectInzhur,
    disconnectBinance,
    disconnectRevolutX,
  };
}

interface HookStore {
  load: () => void;
  restoreInstitutionOpen: () => void;
}

export function accountsHooks(store: HookStore): void {
  store.restoreInstitutionOpen();
  store.load();
}
