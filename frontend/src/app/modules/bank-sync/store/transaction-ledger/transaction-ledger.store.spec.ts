import {provideHttpClient} from '@angular/common/http';
import {HttpErrorResponse} from '@angular/common/http';
import {provideHttpClientTesting} from '@angular/common/http/testing';
import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter, Router} from '@angular/router';
import {RouterTestingHarness} from '@angular/router/testing';
import {ERROR_MESSAGES, provideApiBaseUrl} from '@lifekit-hq/core';
import {patchState} from '@ngrx/signals';
import {unprotected} from '@ngrx/signals/testing';
import {NEVER, type Observable, of, throwError} from 'rxjs';
import {beforeEach, describe, expect, it, vi} from 'vitest';

import {ERROR_MESSAGES_REGISTRY} from '../../../../core/errors/error-messages.registry';
import {type SpendingSummary} from '../../models/dashboard/spending-summary.model';
import {BankSyncService} from '../../services/bank-sync.service';
import {type TransactionLedgerState} from './transaction-ledger.state';
import {TransactionLedgerStore} from './transaction-ledger.store';

@Component({
  selector: 'fns-ledger-host',
  template: '',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [TransactionLedgerStore],
})
class HostComponent {
  public readonly store = inject(TransactionLedgerStore);
}

@Component({
  selector: 'fns-ledger-elsewhere',
  template: '',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
class ElsewhereComponent {}

const service = {
  getAllTransactions: vi.fn(() => NEVER),
  getSpendingSummary: vi.fn((): Observable<SpendingSummary> => NEVER),
  getAccounts: vi.fn(() => NEVER),
  recategorizeTransaction: vi.fn(),
};

async function open(url: string) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideApiBaseUrl('http://localhost/api/v1'),
      provideRouter([{path: 'transactions', component: HostComponent}]),
      {provide: BankSyncService, useValue: service},
      {provide: ERROR_MESSAGES, useValue: ERROR_MESSAGES_REGISTRY},
    ],
  });
  const harness = await RouterTestingHarness.create();
  const host = await harness.navigateByUrl(url, HostComponent);
  await harness.fixture.whenStable();
  return {harness, store: host.store, router: TestBed.inject(Router)};
}

/** Flushes the store's URL-writing effect, then waits for the navigation it started. */
async function settle(fixture: {whenStable: () => Promise<unknown>}): Promise<void> {
  TestBed.tick();
  await fixture.whenStable();
}

const DATE_FROM = '2026-06-01';
const DATE_TO = '2026-08-31';

beforeEach(() => {
  service.getAllTransactions.mockClear();
  service.getSpendingSummary.mockReset();
  service.getSpendingSummary.mockImplementation(() => NEVER);
});

describe('TransactionLedgerStore URL → state', () => {
  it('reads every filter param into state and loads that filter', async () => {
    const {store} = await open(
      `/transactions?account=acc-1&type=credit&category=FOOD&from=${DATE_FROM}&to=${DATE_TO}&q=netflix`
    );

    expect(store.accountId()).toBe('acc-1');
    expect(store.transactionType()).toBe('credit');
    expect(store.categories()).toEqual(['FOOD']);
    expect(store.from()).toBe(DATE_FROM);
    expect(store.to()).toBe(DATE_TO);
    expect(store.search()).toBe('netflix');
    expect(service.getAllTransactions).toHaveBeenCalledTimes(1);
    expect(service.getAllTransactions).toHaveBeenCalledWith({
      offset: 0,
      limit: 50,
      accountId: 'acc-1',
      transactionType: 'credit',
      category: ['FOOD'],
      from: DATE_FROM,
      to: DATE_TO,
      search: 'netflix',
    });
  });

  it('keeps every default when no param is present', async () => {
    const {store, router} = await open('/transactions');

    expect(store.accountId()).toBeNull();
    expect(store.transactionType()).toBeNull();
    expect(store.categories()).toEqual([]);
    expect(store.from()).toBeNull();
    expect(store.to()).toBeNull();
    expect(store.search()).toBe('');
    expect(router.url).toBe('/transactions');
    expect(service.getAllTransactions).toHaveBeenCalledWith({offset: 0, limit: 50});
  });

  it('falls back to the default for an unknown type', async () => {
    const {store} = await open('/transactions?type=bogus');

    expect(store.transactionType()).toBeNull();
  });

  it.each(['garbage', '2026-8-1', '2026-08-01T00:00:00'])(
    'reads a malformed date %s as an open bound',
    async date => {
      const {store} = await open(`/transactions?from=${date}&to=${date}`);

      expect(store.from()).toBeNull();
      expect(store.to()).toBeNull();
    }
  );

  it('reads an empty account or category as absent', async () => {
    const {store} = await open('/transactions?account=&category=');

    expect(store.accountId()).toBeNull();
    expect(store.categories()).toEqual([]);
  });

  it('follows the URL when it changes after load and reloads once', async () => {
    const {harness, store} = await open('/transactions?account=acc-1&q=netflix');
    service.getAllTransactions.mockClear();

    await harness.navigateByUrl('/transactions?type=debit');
    await settle(harness.fixture);

    expect(store.accountId()).toBeNull();
    expect(store.search()).toBe('');
    expect(store.transactionType()).toBe('debit');
    expect(service.getAllTransactions).toHaveBeenCalledTimes(1);
  });
});

describe('TransactionLedgerStore state → URL', () => {
  type Change = Partial<
    Pick<TransactionLedgerState, 'accountId' | 'transactionType' | 'categories' | 'from' | 'to'>
  >;

  it.each<[string, Change, string]>([
    ['account', {accountId: 'acc-1'}, '/transactions?account=acc-1'],
    ['type', {transactionType: 'debit'}, '/transactions?type=debit'],
    ['category', {categories: ['FOOD']}, '/transactions?category=FOOD'],
    ['from', {from: DATE_FROM}, `/transactions?from=${DATE_FROM}`],
    ['to', {to: DATE_TO}, `/transactions?to=${DATE_TO}`],
  ])('writes a changed %s without adding a history entry', async (_, change, expected) => {
    const {harness, store, router} = await open('/transactions');
    const entries = history.length;

    patchState(unprotected(store), change);
    await settle(harness.fixture);

    expect(router.url).toBe(expected);
    expect(history.length).toBe(entries);
  });

  it('writes the search, keeps the other params and does not add a history entry', async () => {
    const {harness, store, router} = await open('/transactions?account=acc-1');
    const entries = history.length;

    store.setSearch('spotify');
    await settle(harness.fixture);

    expect(router.url).toBe('/transactions?account=acc-1&q=spotify');
    expect(history.length).toBe(entries);
  });

  it('drops a param again when it returns to its default', async () => {
    const {harness, store, router} = await open(
      `/transactions?type=debit&from=${DATE_FROM}&q=spotify`
    );

    patchState(unprotected(store), {transactionType: null, from: null});
    store.setSearch('');
    await settle(harness.fixture);

    expect(router.url).toBe('/transactions');
  });

  it('treats a blank search as no search', async () => {
    const {harness, store, router} = await open('/transactions?q=spotify');

    store.setSearch('   ');
    await settle(harness.fixture);

    expect(store.search()).toBe('');
    expect(router.url).toBe('/transactions');
  });
});

describe('TransactionLedgerStore accounts', () => {
  const ACCOUNT = {accountId: 'acc-1', bankName: 'Test Bank', accountNumberLast4: '1234'};

  it('says nothing about connected accounts until the accounts read answers', async () => {
    const {store} = await open('/transactions');

    expect(store.accounts()).toEqual([]);
    expect(store.noAccounts()).toBe(false);
  });

  it.each([
    {answer: [], none: true},
    {answer: [ACCOUNT], none: false},
  ])('reads $answer.length connected accounts as none: $none', async ({answer, none}) => {
    service.getAccounts.mockReturnValueOnce(of({accounts: answer}) as never);
    const {store} = await open('/transactions');

    expect(store.noAccounts()).toBe(none);
  });
});

describe('TransactionLedgerStore async status', () => {
  const ITEM = {transactionId: 'tx-1'};
  const page = {items: [ITEM], totalCount: 1, offset: 0, limit: 50, hasMore: false};

  it('is loading, then success; an empty page reads as empty', async () => {
    const {store} = await open('/transactions');
    expect(store.status()).toBe('loading');
    expect(store.isLoading()).toBe(true);
    expect(store.isEmpty()).toBe(false);

    service.getAllTransactions.mockReturnValueOnce(
      of({...page, items: [], totalCount: 0}) as never
    );
    store.load();

    expect(store.status()).toBe('success');
    expect(store.isLoading()).toBe(false);
    expect(store.isEmpty()).toBe(true);
    expect(store.errorMessage()).toBe('');
  });

  it('shows the default message on a failed load and never reads as empty', async () => {
    const {store} = await open('/transactions');
    service.getAllTransactions.mockReturnValueOnce(
      throwError(() => new HttpErrorResponse({status: 500, error: {errorCode: 'UNKNOWN'}}))
    );
    store.load();

    expect(store.status()).toBe('error');
    expect(store.errorMessage()).toBe('Failed to load transactions. Try again.');
    expect(store.isEmpty()).toBe(false);
  });

  it('keeps the rows on a failed next page and through its retry', async () => {
    const {store} = await open('/transactions');
    service.getAllTransactions.mockReturnValueOnce(of(page) as never);
    store.load();
    service.getAllTransactions.mockReturnValueOnce(
      throwError(() => new HttpErrorResponse({status: 500}))
    );
    store.loadMore();

    expect(store.status()).toBe('success');
    expect(store.hasAppendError()).toBe(true);
    expect(store.transactions()).toHaveLength(1);

    service.getAllTransactions.mockReturnValueOnce(NEVER);
    store.loadMore();

    expect(store.isAppendLoading()).toBe(true);
    expect(store.hasAppendError()).toBe(false);
    expect(store.transactions()).toHaveLength(1);
  });

  it('keeps the rows on screen while a reload is in flight', async () => {
    const {store} = await open('/transactions');
    service.getAllTransactions.mockReturnValueOnce(of(page) as never);
    store.load();
    service.getAllTransactions.mockReturnValueOnce(NEVER);
    store.retry();

    expect(store.status()).toBe('loading');
    expect(store.transactions()).toHaveLength(1);
  });
});

describe('TransactionLedgerStore revisit', () => {
  const PAGE = {
    items: [{transactionId: 'tx-1'}],
    totalCount: 1,
    offset: 0,
    limit: 50,
    hasMore: false,
  };

  async function visitAndLeave(
    url: string,
    beforeLeave: (store: InstanceType<typeof TransactionLedgerStore>) => void = () => undefined
  ) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideApiBaseUrl('http://localhost/api/v1'),
        provideRouter([
          {path: 'transactions', component: HostComponent},
          {path: 'elsewhere', component: ElsewhereComponent},
        ]),
        {provide: BankSyncService, useValue: service},
        {provide: ERROR_MESSAGES, useValue: ERROR_MESSAGES_REGISTRY},
      ],
    });
    service.getAllTransactions.mockReturnValueOnce(of(PAGE) as never);
    const harness = await RouterTestingHarness.create();
    const host = await harness.navigateByUrl(url, HostComponent);
    await harness.fixture.whenStable();
    beforeLeave(host.store);
    await harness.navigateByUrl('/elsewhere', ElsewhereComponent);
    return harness;
  }

  async function revisit(harness: RouterTestingHarness, url: string) {
    const host = await harness.navigateByUrl(url, HostComponent);
    await harness.fixture.whenStable();
    return host.store;
  }

  it('repaints rows loaded for the same filter and revalidates them', async () => {
    const harness = await visitAndLeave('/transactions?account=acc-1');
    service.getAllTransactions.mockReturnValueOnce(NEVER);

    const store = await revisit(harness, '/transactions?account=acc-1');

    expect(store.transactions()).toHaveLength(1);
    expect(store.revalidating()).toBe(true);
    expect(store.status()).toBe('loading');
    expect(store.accountId()).toBe('acc-1');
  });

  it('keeps the restored rows when their revalidation fails', async () => {
    const harness = await visitAndLeave('/transactions?account=acc-1');
    service.getAllTransactions.mockReturnValueOnce(
      throwError(() => new HttpErrorResponse({status: 500}))
    );

    const store = await revisit(harness, '/transactions?account=acc-1');

    expect(store.status()).toBe('error');
    expect(store.transactions()).toHaveLength(1);
  });

  it('does not restore rows loaded for another filter', async () => {
    const harness = await visitAndLeave('/transactions?account=acc-1');
    service.getAllTransactions.mockReturnValueOnce(NEVER);

    const store = await revisit(harness, '/transactions?account=acc-2');

    expect(store.transactions()).toEqual([]);
    expect(store.revalidating()).toBe(false);
    expect(store.accountId()).toBe('acc-2');
  });

  it('refuses rows cached for the empty filter when the URL asks for an account', async () => {
    const harness = await visitAndLeave('/transactions');
    service.getAllTransactions.mockReturnValueOnce(NEVER);

    const store = await revisit(harness, '/transactions?account=acc-1');

    expect(store.transactions()).toEqual([]);
    expect(store.revalidating()).toBe(false);
    expect(store.accountId()).toBe('acc-1');
  });

  it('does not carry a filter picked just before leaving into the next visit', async () => {
    const harness = await visitAndLeave('/transactions', store =>
      patchState(unprotected(store), {accountId: 'acc-2'})
    );
    service.getAllTransactions.mockReturnValueOnce(NEVER);

    const store = await revisit(harness, '/transactions');

    expect(store.accountId()).toBeNull();
    expect(store.transactions()).toHaveLength(1);
  });
});

describe('TransactionLedgerStore spending insight', () => {
  const SUMMARY: SpendingSummary = {
    outflow: 1000,
    currency: 'EUR',
    topCategory: 'FOOD_AND_DRINK',
    categories: [
      {category: 'FOOD_AND_DRINK', amount: 750},
      {category: 'UNCATEGORIZED', amount: 250},
    ],
    notSpendingIds: [],
    inflow: 2400,
  };

  it('reads the outflow for the account and dates on screen', async () => {
    service.getSpendingSummary.mockReturnValue(of(SUMMARY));

    const {store} = await open(`/transactions?account=acc-1&from=${DATE_FROM}&to=${DATE_TO}`);

    expect(service.getSpendingSummary).toHaveBeenCalledWith({
      accountId: 'acc-1',
      from: DATE_FROM,
      to: DATE_TO,
    });
    expect(store.outflow()).toEqual({amount: 1000, currency: 'EUR'});
  });

  // FIS-116 concept: the PC pane's categories are the summary line's own outflow, split.
  it('splits that outflow by category with each share, in the summary currency', async () => {
    service.getSpendingSummary.mockReturnValue(of(SUMMARY));

    const {store} = await open('/transactions');

    expect(store.categorySpend()).toEqual([
      {category: 'FOOD_AND_DRINK', amount: 750, currency: 'EUR', sharePct: 75},
      {category: 'UNCATEGORIZED', amount: 250, currency: 'EUR', sharePct: 25},
    ]);
  });

  it('is not narrowed by the search, category or type filters', async () => {
    service.getSpendingSummary.mockReturnValue(of(SUMMARY));

    const {store} = await open('/transactions?q=netflix&category=FOOD&type=credit');

    expect(service.getSpendingSummary).toHaveBeenCalledTimes(1);
    expect(service.getSpendingSummary).toHaveBeenCalledWith({
      accountId: null,
      from: null,
      to: null,
    });
    expect(store.outflow()).toEqual({amount: 1000, currency: 'EUR'});
  });

  it('names the money in over the same account and dates', async () => {
    service.getSpendingSummary.mockReturnValue(of(SUMMARY));

    const {store} = await open(`/transactions?account=acc-1&from=${DATE_FROM}&to=${DATE_TO}`);

    expect(store.inflow()).toEqual({amount: 2400, currency: 'EUR'});
  });

  it('is unknown until the server has answered', async () => {
    const {store} = await open('/transactions');

    expect(store.outflow()).toBeNull();
    expect(store.inflow()).toBeNull();
  });

  it('moves a changed row to its new category and reads the categories again', async () => {
    service.getSpendingSummary.mockReturnValue(of(SUMMARY));
    const {store} = await open('/transactions');
    const row = {transactionId: 'tx-1', merchantCategory: 'FOOD_AND_DRINK'};
    service.getAllTransactions.mockReturnValueOnce(
      of({
        items: [row, {transactionId: 'tx-2', merchantCategory: 'FOOD_AND_DRINK'}],
        totalCount: 2,
        offset: 0,
        limit: 50,
        hasMore: false,
      }) as never
    );
    store.load();
    service.recategorizeTransaction.mockReturnValue(
      of({
        transactionId: 'tx-1',
        previousCategory: 'FOOD_AND_DRINK',
        category: 'ENTERTAINMENT',
        changed: true,
      })
    );

    store.changeCategory({transactionId: 'tx-1', category: 'ENTERTAINMENT'});

    expect(store.transactions().map(t => t.merchantCategory)).toEqual([
      'ENTERTAINMENT',
      'FOOD_AND_DRINK',
    ]);
    expect(service.getSpendingSummary).toHaveBeenCalledTimes(2);
  });

  it('drops the figure of another account while the new account is read', async () => {
    service.getSpendingSummary.mockReturnValueOnce(of(SUMMARY));
    const {store} = await open('/transactions?account=acc-1');
    expect(store.outflow()).not.toBeNull();

    patchState(unprotected(store), {accountId: 'acc-2'});
    TestBed.tick();

    expect(service.getSpendingSummary).toHaveBeenLastCalledWith({
      accountId: 'acc-2',
      from: null,
      to: null,
    });
    expect(store.outflow()).toBeNull();
  });
});
