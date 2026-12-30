import {patchState, type WritableStateSource} from '@ngrx/signals';

import {type SyncStreakAccount} from '../../models/sync-streak/sync-streak.model';
import {type SyncStreaksState} from './sync-streaks.state';

export function syncStreaksMethods(store: WritableStateSource<SyncStreaksState>) {
  return {
    setStreaks(streaks: SyncStreakAccount[]): void {
      patchState(store, {streaks});
    },
  };
}
