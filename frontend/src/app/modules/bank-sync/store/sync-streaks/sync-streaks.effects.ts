import {inject} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {catchError, EMPTY, pipe, switchMap, tap} from 'rxjs';

import {type SyncStreakAccount} from '../../models/sync-streak/sync-streak.model';
import {SyncStreakService} from '../../services/sync-streak.service';

interface EffectsStore {
  setStreaks: (streaks: SyncStreakAccount[]) => void;
  setLoading: () => void;
  setSuccess: () => void;
  setError: (errorCode: Nullable<string>) => void;
}

export function syncStreaksEffects(store: EffectsStore) {
  const api = inject(SyncStreakService);
  return {
    /**
     * A failed load leaves the count out rather than showing a second error on Accounts. A failed reload
     * clears the last runs too, so the page never shows days older than the accounts beside them.
     */
    load: rxMethod<void>(
      pipe(
        tap(() => store.setLoading()),
        switchMap(() =>
          api.getStreaks().pipe(
            tap(result => {
              store.setStreaks(result.accounts);
              store.setSuccess();
            }),
            catchError(() => {
              store.setStreaks([]);
              store.setError(null);
              return EMPTY;
            })
          )
        )
      )
    ),
  };
}

export function syncStreaksHooks(store: {load: () => unknown}): void {
  store.load();
}
