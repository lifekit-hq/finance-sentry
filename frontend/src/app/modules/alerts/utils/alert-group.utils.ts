import {type Alert} from '@shared/models/alert/alert.model';

export interface AlertGroups {
  needsYou: Alert[];
  information: Alert[];
}

export class AlertGroupUtils {
  /**
   * An open alert of Error or Warning severity needs the owner; a resolved one or an Info one is
   * for their information. The server's unread count (the Alerts badge) uses the same line.
   */
  public static needsYou(alert: Pick<Alert, 'severity' | 'isResolved'>): boolean {
    return !alert.isResolved && alert.severity !== 'Info';
  }

  /** Splits a newest-first list into the two groups, keeping each group's order. */
  public static split(alerts: readonly Alert[]): AlertGroups {
    const needsYou: Alert[] = [];
    const information: Alert[] = [];
    for (const item of alerts) {
      (AlertGroupUtils.needsYou(item) ? needsYou : information).push(item);
    }
    return {needsYou, information};
  }
}
