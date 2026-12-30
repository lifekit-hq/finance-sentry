import {inject} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {catchError, EMPTY, pipe, switchMap, tap} from 'rxjs';

import {type Institution} from '../../../../shared/models/wealth/wealth.model';
import {WealthService} from '../../services/wealth.service';

interface EffectsStore {
  setInstitutions: (institutions: Institution[]) => void;
  setLoading: () => void;
  setSuccess: () => void;
  setError: (errorCode: Nullable<string>) => void;
}

export function syncBannerEffects(store: EffectsStore) {
  const api = inject(WealthService);
  return {
    /** The connections behind the summary; a failed load shows no banner rather than a second error on Home. */
    load: rxMethod<void>(
      pipe(
        tap(() => store.setLoading()),
        switchMap(() =>
          api.getSummary().pipe(
            tap(summary => {
              store.setInstitutions(summary.categories.flatMap(section => section.institutions));
              store.setSuccess();
            }),
            catchError(() => {
              store.setError(null);
              return EMPTY;
            })
          )
        )
      )
    ),
  };
}

export function syncBannerHooks(store: {load: () => unknown}): void {
  store.load();
}
