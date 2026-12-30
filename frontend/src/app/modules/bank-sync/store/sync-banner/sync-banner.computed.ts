import {computed, type Signal} from '@angular/core';

import {type Institution} from '../../../../shared/models/wealth/wealth.model';
import {SyncHealthUtils} from '../../utils/sync-health.utils';

interface StateSignals {
  institutions: Signal<Institution[]>;
}

export function syncBannerComputed(store: StateSignals) {
  const stopped = computed(() => SyncHealthUtils.awaitingOwner(store.institutions()));
  return {
    stopped,
    title: computed(() => SyncHealthUtils.bannerTitle(stopped())),
    detail: computed(() => SyncHealthUtils.bannerDetail(stopped())),
  };
}
