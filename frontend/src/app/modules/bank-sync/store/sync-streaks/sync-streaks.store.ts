import {withAsyncStatus} from '@lifekit-hq/core';
import {signalStore, withHooks, withMethods, withState} from '@ngrx/signals';

import {syncStreaksEffects, syncStreaksHooks} from './sync-streaks.effects';
import {syncStreaksMethods} from './sync-streaks.methods';
import {initialSyncStreaksState} from './sync-streaks.state';

/** Page-scoped: the unattended days Accounts shows for each institution. */
export const SyncStreaksStore = signalStore(
  withState(initialSyncStreaksState),
  withAsyncStatus(),
  withMethods(syncStreaksMethods),
  withMethods(syncStreaksEffects),
  withHooks({onInit: syncStreaksHooks})
);
