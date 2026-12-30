import {type Nullable} from '@lifekit-hq/ui';
import {type Alert} from '@shared/models/alert/alert.model';
import {type AlertNavigation} from '@shared/models/alert-destination/alert-destination.model';
import {AlertMessageUtils} from '@shared/utils/alert-message.utils';
import {AlertTypeUtils} from '@shared/utils/alert-type.utils';

import {AppRoute} from '../enums/app-route/app-route.enum';

// Dossier alerts carry the ticker as their reference label; a non-ticker label (the radar
// feed-freshness alert says "freshness") has no dossier to open.
const TICKER = /^[A-Z0-9][A-Z0-9.-]{0,14}$/;

/** The alert fields a destination is derived from; a fired event carries the first three. */
export type AlertDestinationSource = Pick<Alert, 'type' | 'message' | 'referenceLabel' | 'appPath'>;

// The one button an alert's detail offers, worded by the page it opens.
const ACTION_LABELS: Record<string, string> = {
  [AppRoute.Accounts]: 'Open accounts',
  [AppRoute.AccountsList]: 'Open accounts',
  [AppRoute.Transactions]: 'See transactions',
  [AppRoute.Budgets]: 'Open budgets',
  [AppRoute.Subscriptions]: 'Open subscriptions',
  [AppRoute.Dashboard]: 'Open Home',
};
const DEFAULT_ACTION_LABEL = 'Open';

export class AlertDestinationUtils {
  /** The label of the alert's one action, or null when tapping it opens nowhere. */
  public static actionLabel(source: AlertDestinationSource): Nullable<string> {
    const navigation = AlertDestinationUtils.resolve(source);
    if (!navigation) {
      return null;
    }
    if (navigation.kind === 'external') {
      return 'Open filing';
    }
    const path = navigation.kind === 'route' ? navigation.commands.join('/') : navigation.url;
    const dossier = `${AppRoute.AssetDossier}/`;
    if (path.startsWith(dossier)) {
      return `Open ${path.slice(dossier.length).split(/[/?]/)[0]}`;
    }
    return ACTION_LABELS[path.split('?')[0]] ?? DEFAULT_ACTION_LABEL;
  }

  /** Where tapping the alert goes: the server-resolved appPath, else the type's coarse destination, or null when the alert only gets marked read. */
  public static resolve(alert: AlertDestinationSource): Nullable<AlertNavigation> {
    if (alert.type === 'FilingLanded') {
      const url = AlertMessageUtils.filingUrl(alert.message);
      if (url) {
        return {kind: 'external', url};
      }
    }

    // The server keeps merchant names out of the path it stores (spec 859 FR-003), so a
    // duplicate charge narrows to its merchant's charges here, from the statement name its message
    // quotes (its reference label is a normalized key the ledger search does not match).
    if (alert.type === 'DuplicateCharge') {
      const merchant = AlertMessageUtils.duplicateChargeMerchant(alert.message);
      if (merchant) {
        return {kind: 'url', url: `${AppRoute.Transactions}?q=${encodeURIComponent(merchant)}`};
      }
    }

    const appPath = alert.appPath?.trim();
    if (appPath && appPath.startsWith('/') && !appPath.startsWith('//')) {
      return {kind: 'url', url: appPath};
    }

    const destination = AlertTypeUtils.meta(alert.type).destination;
    if (destination === 'none') {
      return null;
    }
    if (destination === 'dossier') {
      return AlertDestinationUtils.dossier(alert.referenceLabel);
    }
    return {kind: 'route', commands: [destination]};
  }

  /** The asset dossier of a ticker label, or null when the label is not a ticker. */
  public static dossier(label: Nullable<string>): Nullable<AlertNavigation> {
    const symbol = label?.trim() ?? '';
    return TICKER.test(symbol) ? {kind: 'route', commands: [AppRoute.AssetDossier, symbol]} : null;
  }
}
