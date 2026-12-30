import {patchState, type WritableStateSource} from '@ngrx/signals';

import {type Institution} from '../../../../shared/models/wealth/wealth.model';
import {type SyncBannerState} from './sync-banner.state';

export function syncBannerMethods(store: WritableStateSource<SyncBannerState>) {
  return {
    setInstitutions(institutions: Institution[]): void {
      patchState(store, {institutions});
    },
  };
}
