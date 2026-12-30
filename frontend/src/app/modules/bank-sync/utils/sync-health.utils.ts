import {formatRelativeTime} from '@lifekit-hq/core/format';
import {type Nullable} from '@lifekit-hq/ui';

import {type Institution, type SyncStatus} from '../../../shared/models/wealth/wealth.model';

/** Two names still read in a title; more are counted. */
const NAMED_IN_TITLE = 2;

/** Whether a connection has stopped and what it says about it, the same on Home's banner and on Accounts. */
export class SyncHealthUtils {
  /** Only the owner can fix it: the provider refused the credential (`reconnect_needed` comes from its health). */
  public static needsReconnect(status: SyncStatus): boolean {
    return status === 'reauth_required' || status === 'reconnect_needed';
  }

  /** Stopped: it needs the owner, or its sync failed outright. */
  public static stopped(status: SyncStatus): boolean {
    return status === 'failed' || SyncHealthUtils.needsReconnect(status);
  }

  /** The warning line on a stopped connection's row: "Stopped 2d ago", from its last good sync. */
  public static stoppedLine(institution: Pick<Institution, 'lastSuccessfulSyncTimestamp'>): string {
    const last = institution.lastSuccessfulSyncTimestamp;
    return last ? `Stopped ${formatRelativeTime(last)}` : 'Never synced';
  }

  /** What stopping means and what fixes it, in one sentence. */
  public static stoppedReason(institution: Pick<Institution, 'syncStatus'>): string {
    return SyncHealthUtils.needsReconnect(institution.syncStatus)
      ? 'Its balances stay as they were until you sign in again.'
      : 'Its balances stay as they were while the sync keeps failing.';
  }

  /**
   * What the sync is doing, in words: what is wrong, how long ago it last synced while it waits, or
   * null while it is healthy or mid-sync.
   */
  public static note(
    institution: Pick<Institution, 'syncStatus' | 'lastSyncTimestamp'>
  ): Nullable<string> {
    const status = institution.syncStatus;
    if (SyncHealthUtils.needsReconnect(status)) {
      return 'Reconnect needed';
    }
    if (status === 'failed') {
      return 'Sync failed';
    }
    if (status === 'dormant') {
      return 'Dormant';
    }
    if (status === 'syncing') {
      return null;
    }
    if (!institution.lastSyncTimestamp) {
      return 'Not synced yet';
    }
    const since = formatRelativeTime(institution.lastSyncTimestamp);
    if (status === 'retrying') {
      return `Retrying ${since}`;
    }
    return status === 'stale' ? `Stale ${since}` : null;
  }

  /** A healthy connection says when it last synced, so every row answers how fresh it is. */
  public static healthyNote(
    institution: Pick<Institution, 'syncStatus' | 'lastSyncTimestamp'>
  ): Nullable<string> {
    return institution.syncStatus !== 'syncing' && institution.lastSyncTimestamp
      ? `Synced ${formatRelativeTime(institution.lastSyncTimestamp)}`
      : null;
  }

  /** The status in words for the avatar dot and the detail: the note, or when a healthy one last synced. */
  public static statusLabel(
    institution: Pick<Institution, 'syncStatus' | 'lastSyncTimestamp'>
  ): string {
    if (institution.syncStatus === 'syncing') {
      return 'Syncing…';
    }
    const since = institution.lastSyncTimestamp
      ? formatRelativeTime(institution.lastSyncTimestamp)
      : null;
    return SyncHealthUtils.note(institution) ?? `Last synced ${since ?? 'never'}`;
  }

  /** The banner's second line: when the one connection stopped and why, or why several did. */
  public static bannerDetail(institutions: Institution[]): string {
    const [only] = institutions;
    return institutions.length === 1 && only
      ? `${SyncHealthUtils.stoppedLine(only)}. ${SyncHealthUtils.stoppedReason(only)}`
      : 'Their balances stay as they were until you sign in again.';
  }

  /** The institutions on Home's banner: the ones only the owner can bring back. */
  public static awaitingOwner(institutions: Institution[]): Institution[] {
    return institutions.filter(institution =>
      SyncHealthUtils.needsReconnect(institution.syncStatus)
    );
  }

  /** "Monzo stopped syncing", "Monzo and Binance stopped syncing", "3 connections stopped syncing". */
  public static bannerTitle(institutions: Pick<Institution, 'name'>[]): Nullable<string> {
    const [first, second] = institutions;
    if (!first) {
      return null;
    }
    if (institutions.length === 1) {
      return `${first.name} stopped syncing`;
    }
    return institutions.length === NAMED_IN_TITLE
      ? `${first.name} and ${second.name} stopped syncing`
      : `${institutions.length} connections stopped syncing`;
  }
}
