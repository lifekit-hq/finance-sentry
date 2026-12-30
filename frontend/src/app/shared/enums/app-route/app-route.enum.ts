export enum AppRoute {
  Root = '/',
  Login = '/login',
  AccessDenied = '/access-denied',
  McpConnect = '/mcp/connect',
  Privacy = '/privacy',
  Terms = '/terms',
  Accounts = '/accounts',
  AccountsList = '/accounts/list',
  Dashboard = '/dashboard',
  FlowBreakdown = '/dashboard/breakdown',
  Transactions = '/transactions',
  Income = '/income',
  Investments = '/investments',
  Budgets = '/budgets',
  Subscriptions = '/subscriptions',
  Alerts = '/alerts',
  Watchlist = '/watchlist',
  Ledger = '/ledger',
  LedgerDecisions = '/ledger/decisions',
  LedgerDecision = '/ledger/decision',
  Settings = '/settings',
  SettingsPeople = '/settings/people',
  More = '/more',
  AssetDossier = '/assets',
}

export const ASSET_DOSSIER_SYMBOL_PARAM = 'symbol';

export const LEDGER_DECISION_ID_PARAM = 'id';

/** The Decisions queue's query naming the proposal its detail opens on. */
export const LEDGER_DECISION_QUERY_PARAM = 'decision';
