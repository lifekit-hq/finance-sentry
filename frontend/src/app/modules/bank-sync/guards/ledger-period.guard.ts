import {inject} from '@angular/core';
import {type CanActivateFn, Router} from '@angular/router';

import {AppRoute} from '../../../shared/enums/app-route/app-route.enum';
import {LedgerPeriodUtils} from '../utils/ledger-period.utils';

/**
 * Transactions opens on This month. Only a bare `/transactions` is sent there: a link that carries
 * any filter (an account, a search, a type, dates) keeps the ledger it asked for. The guard runs
 * when the page is entered, never on the page's own filter changes, so turning This month off still
 * shows all time.
 */
export const ledgerPeriodGuard: CanActivateFn = route =>
  route.queryParamMap.keys.length > 0
    ? true
    : inject(Router).createUrlTree([AppRoute.Transactions], {
        queryParams: LedgerPeriodUtils.dates('this-month'),
      });
