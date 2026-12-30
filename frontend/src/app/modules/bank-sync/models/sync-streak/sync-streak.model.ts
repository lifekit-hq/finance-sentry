import {type Nullable} from '@lifekit-hq/ui';

/** One synced subject's run of days with no owner action, as `GET /sync-streaks` returns it. */
export interface SyncStreakAccount {
  provider: string;
  kind: string;
  /** A bank account's id, or the credential's for a provider that reports no accounts. */
  id: string;
  currentDays: number;
  longestDays: number;
  lastResetReason: Nullable<string>;
  lastResetOn: Nullable<string>;
  trackedSince: Nullable<string>;
  /** The consent lapsed and no sync has succeeded since: the run is held, not running. */
  awaitingReconsent: boolean;
  meetsTarget: boolean;
}

export interface SyncStreaksResult {
  asOf: string;
  targetDays: number;
  allMeetTarget: boolean;
  accounts: SyncStreakAccount[];
}

/** An institution's run: its shortest subject's days, since one stopped account stops the institution's count. */
export interface InstitutionStreak {
  days: number;
  held: boolean;
}
