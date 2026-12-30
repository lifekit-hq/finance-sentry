import {type Institution} from '../../../../shared/models/wealth/wealth.model';

export interface SyncBannerState {
  /** Every connected institution, as the wealth summary lists them; empty until it loads or when it fails. */
  institutions: Institution[];
}

export const initialSyncBannerState: SyncBannerState = {
  institutions: [],
};
