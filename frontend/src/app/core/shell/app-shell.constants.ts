import type {NavItem} from '@lifekit-hq/ui';

import {AppRoute} from '../../shared/enums/app-route/app-route.enum';
import {Permission} from '../../shared/enums/permission/permission.enum';

/** Palette action id that opens the account-connection flow. */
export const CONNECT_ACTION_ID = '_connect';

/**
 * Nav routes and palette entries shown only to users holding the given permission (UX only; the API
 * enforces). Entries not listed here are shown to every signed-in user.
 */
export const PERMISSION_BY_ENTRY: Readonly<Record<string, Permission>> = {
  [AppRoute.LedgerDecisions]: Permission.AiUse,
  [AppRoute.SettingsPeople]: Permission.UsersManage,
  [CONNECT_ACTION_ID]: Permission.ConnectionsManage,
};

const MORE_GROUP = 'More';

/**
 * The app's nav destinations, in sidebar order. The shell adds the Alerts badge; the More page lists
 * the ones past the phone tabs. Settings is not one of them: it is reached from the account menu
 * (and the More page's account card), as the app-shell standard has it.
 */
export const NAV_ITEMS: readonly NavItem[] = [
  {label: 'Home', icon: 'LayoutDashboard', route: AppRoute.Dashboard},
  {label: 'Accounts', icon: 'Building2', route: AppRoute.AccountsList},
  {label: 'Transactions', icon: 'ArrowLeftRight', route: AppRoute.Transactions},
  {label: 'Alerts', icon: 'Bell', route: AppRoute.Alerts},
  // The pages past the phone tabs sit under the heading the phone's More tab carries.
  {label: 'Budgets', icon: 'Zap', route: AppRoute.Budgets, group: MORE_GROUP},
  {label: 'Subscriptions', icon: 'RefreshCw', route: AppRoute.Subscriptions, group: MORE_GROUP},
  {label: 'Watchlist', icon: 'Eye', route: AppRoute.Watchlist, group: MORE_GROUP},
  {label: 'Decisions', icon: 'ListChecks', route: AppRoute.LedgerDecisions, group: MORE_GROUP},
];

/** Nav routes shown as bottom tabs below the md breakpoint; every other nav item is on the More page. */
export const PHONE_TAB_ROUTES: readonly string[] = [
  AppRoute.Dashboard,
  AppRoute.AccountsList,
  AppRoute.Transactions,
  AppRoute.Alerts,
];

/** Palette action that reloads the page on screen: the keyboard way to what pull to refresh does by touch. */
export const REFRESH_ACTION_ID = '_refresh_page';
export const REFRESH_LABEL = 'Refresh this page';
