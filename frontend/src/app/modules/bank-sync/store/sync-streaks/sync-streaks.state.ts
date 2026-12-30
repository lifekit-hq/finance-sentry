import {type SyncStreakAccount} from '../../models/sync-streak/sync-streak.model';

export interface SyncStreaksState {
  /** Every synced subject's run; empty until it loads or when it fails. */
  streaks: SyncStreakAccount[];
}

export const initialSyncStreaksState: SyncStreaksState = {
  streaks: [],
};
