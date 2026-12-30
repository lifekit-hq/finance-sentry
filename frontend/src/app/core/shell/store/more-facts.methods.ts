import {patchState, type WritableStateSource} from '@ngrx/signals';

import {type MoreFactsReads} from '../models/more-facts.model';
import {type MoreFactsState} from './more-facts.state';

export function moreFactsMethods(store: WritableStateSource<MoreFactsState>) {
  return {
    setReads(reads: MoreFactsReads): void {
      patchState(store, {reads});
    },
  };
}
