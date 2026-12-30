import {withAsyncStatus} from '@lifekit-hq/core';
import {signalStore, withComputed, withHooks, withMethods, withState} from '@ngrx/signals';

import {syncBannerComputed} from './sync-banner.computed';
import {syncBannerEffects, syncBannerHooks} from './sync-banner.effects';
import {syncBannerMethods} from './sync-banner.methods';
import {initialSyncBannerState} from './sync-banner.state';

/** Page-scoped: Home's banner, the connections that stopped and wait for the owner to sign in again. */
export const SyncBannerStore = signalStore(
  withState(initialSyncBannerState),
  withAsyncStatus(),
  withMethods(syncBannerMethods),
  withComputed(syncBannerComputed),
  withMethods(syncBannerEffects),
  withHooks({onInit: syncBannerHooks})
);
