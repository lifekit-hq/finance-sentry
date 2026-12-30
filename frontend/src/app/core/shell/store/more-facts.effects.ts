import {inject} from '@angular/core';
import {rxMethod} from '@ngrx/signals/rxjs-interop';
import {pipe, switchMap, tap} from 'rxjs';

import {type MoreFactsReads} from '../models/more-facts.model';
import {MoreFactsService} from '../services/more-facts.service';

interface StoreMethods {
  setReads(reads: MoreFactsReads): void;
}

export function moreFactsEffects(store: StoreMethods) {
  const service = inject(MoreFactsService);

  /** Reads the facts afresh; the last ones stay on screen until the new ones arrive. */
  const load = rxMethod<boolean>(
    pipe(
      switchMap(canReview => service.load(canReview)),
      tap(reads => store.setReads(reads))
    )
  );

  return {load};
}
