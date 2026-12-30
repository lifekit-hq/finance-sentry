import {inject} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {type Alert} from '@shared/models/alert/alert.model';
import {catchError, EMPTY, pipe, switchMap, tap} from 'rxjs';

import {AlertsService} from '../../services/alerts.service';

interface EffectsStore {
  setTopAlert: (alert: Alert | undefined, unreadCount: number) => void;
  setLoading: () => void;
  setSuccess: () => void;
  setError: (errorCode: Nullable<string>) => void;
}

export function topAlertEffects(store: EffectsStore) {
  const api = inject(AlertsService);
  return {
    /** The first unread, unresolved alert (needs-you first, then newest) and how many the Alerts badge counts. */
    load: rxMethod<void>(
      pipe(
        tap(() => store.setLoading()),
        switchMap(() =>
          api.getAlerts('open', 1, 1).pipe(
            tap(res => {
              store.setTopAlert(res.items[0], res.unreadCount);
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

export function topAlertHooks(store: {load: () => unknown}): void {
  store.load();
}
