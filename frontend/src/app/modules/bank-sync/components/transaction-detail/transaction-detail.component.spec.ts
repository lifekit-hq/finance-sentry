import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {By} from '@angular/platform-browser';
import {provideRouter} from '@angular/router';
import {MenuComponent} from '@lifekit-hq/ui';

import {type CategoryModel} from '../../../../shared/models/category/category.model';
import {CategoryStore} from '../../../../shared/store/categories/categories.store';
import {type MerchantSpend} from '../../models/dashboard/merchant-spend.model';
import {type GlobalTransactionDto} from '../../models/transaction/transaction.model';
import {TransactionDetailComponent} from './transaction-detail.component';

const TX: GlobalTransactionDto = {
  transactionId: 't1',
  accountId: 'a1',
  bankName: 'Monzo',
  currency: 'EUR',
  amount: -42.5,
  amountUsd: -49.1,
  date: '2026-10-06T09:12:00Z',
  postedDate: null,
  description: 'Tesco',
  transactionType: 'debit',
  merchantCategory: 'GROCERIES',
  isPending: false,
  createdAt: '2026-10-06T09:15:00Z',
};

const CHOICES: CategoryModel[] = [
  {key: 'ENTERTAINMENT', label: 'Entertainment', sortOrder: 3, changeGroup: 'daily'},
  {key: 'PERSONAL_CARE', label: 'Personal care', sortOrder: 4, changeGroup: 'daily'},
];

function render(
  tx: Partial<GlobalTransactionDto> = {},
  notSpending = false,
  extra: {choices?: CategoryModel[]; spend?: MerchantSpend} = {}
) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {provide: CategoryStore, useValue: {labelMap: signal({TRANSFER_OUT: 'Transfer out'})}},
    ],
  });
  const fixture = TestBed.createComponent(TransactionDetailComponent);
  fixture.componentRef.setInput('tx', {...TX, ...tx});
  fixture.componentRef.setInput('notSpending', notSpending);
  fixture.componentRef.setInput('categoryChoices', extra.choices ?? []);
  fixture.componentRef.setInput('merchantSpend', extra.spend ?? null);
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  const text = (id: string) =>
    root.querySelector(`[data-testid="${id}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
  return {fixture, root, text};
}

// FIS-153: the plan's detail body, the same in the pane and the sheet: mark, name and when, the
// amount, then account, category and status. Dates read in Europe/Dublin (`npm test` sets TZ).
describe('TransactionDetailComponent', () => {
  it('leads with the name and the day and time it posted', () => {
    const {text, root} = render();
    expect(text('detail-name')).toBe('Tesco');
    expect(text('detail-when')).toBe('6 Oct 2026 at 10:12');
    expect(root.querySelector('cmn-institution-avatar')).not.toBeNull();
  });

  it('prefers the posted date to the transaction date', () => {
    const {text} = render({postedDate: '2026-10-08T14:30:00Z'});
    expect(text('detail-when')).toBe('8 Oct 2026 at 15:30');
  });

  it.each(['2026-10-06T00:00:00Z', '2026-10-06T00:00:00', '2026-10-06'])(
    'gives no time of day for a day-only stamp (%s)',
    date => {
      expect(render({date}).text('detail-when')).toBe('6 Oct 2026');
    }
  );

  it('shows the amount with its sign and currency', () => {
    expect(render().text('detail-amount')).toBe('-€42.50');
  });

  it('says Settled for a posted row and Pending for a pending one', () => {
    expect(render().root.textContent).toContain('Settled');
    TestBed.resetTestingModule();
    const pending = render({isPending: true}).root.textContent;
    expect(pending).toContain('Pending');
    expect(pending).not.toContain('Settled');
  });

  it('says a row the spending figure leaves out is not counted as spending', () => {
    const {text} = render({merchantCategory: 'TRANSFER_OUT', description: 'To Savings'}, true);
    expect(text('detail-not-spending')).toBe('Not counted as spending');
    expect(text('drawer-category-link')).toBe('Transfer out');
  });

  it('says nothing of spending for a row the figure counts', () => {
    expect(render().text('detail-not-spending')).toBeNull();
  });

  it('links the account to its own ledger and closes the drawer around it', () => {
    const {fixture, root} = render();
    const navigated = vi.fn();
    fixture.componentInstance.navigated.subscribe(navigated);
    const link = root.querySelector<HTMLAnchorElement>('[data-testid="drawer-account-link"]');
    expect(link?.getAttribute('href')).toBe('/transactions?account=a1');
    link?.click();
    expect(navigated).toHaveBeenCalledTimes(1);
  });

  it('offers Change category with the categories it may move to, and hands the choice on', () => {
    const {fixture, root} = render({}, false, {choices: CHOICES});
    const trigger = root.querySelector('[data-testid="detail-change-category"]');
    expect(trigger?.textContent?.trim()).toBe('Change category');

    const menu = fixture.debugElement.query(By.directive(MenuComponent))
      .componentInstance as MenuComponent;
    expect(menu.items().map(i => [i.id, i.label])).toEqual([
      ['ENTERTAINMENT', 'Entertainment'],
      ['PERSONAL_CARE', 'Personal care'],
    ]);
    const chosen = vi.fn();
    fixture.componentInstance.categoryChange.subscribe(chosen);
    menu.itemSelect.emit(menu.items()[0]);
    expect(chosen).toHaveBeenCalledWith('ENTERTAINMENT');
  });

  it('offers no Change category with nothing to move to, or for a row not counted as spending', () => {
    expect(render().root.querySelector('[data-testid="detail-change-category"]')).toBeNull();
    TestBed.resetTestingModule();
    const transfer = render({merchantCategory: 'TRANSFER_OUT'}, true, {choices: CHOICES});
    expect(transfer.root.querySelector('[data-testid="detail-change-category"]')).toBeNull();
  });

  it('lets a row with no category be filed under one', () => {
    const {root} = render({merchantCategory: null}, false, {choices: CHOICES});
    expect(root.querySelector('[data-testid="drawer-category-link"]')).toBeNull();
    expect(root.querySelector('[data-testid="detail-change-category"]')).not.toBeNull();
  });

  it('names what the merchant came to, last, once it has more than this row', () => {
    const spend: MerchantSpend = {
      direction: 'out',
      amount: 42.1,
      currency: 'EUR',
      count: 4,
      from: `${new Date().getUTCFullYear()}-01-01`,
    };
    const {text, root} = render({}, false, {spend});
    expect(text('detail-merchant-label')).toBe('At this merchant since January');
    expect(text('detail-merchant-spend')).toBe('€42.10 across 4 payments');
    const merchant = root.querySelector('[data-testid="detail-merchant"]');
    expect(merchant?.parentElement?.lastElementChild).toBe(merchant);
  });

  it('names a payer for money in, and nothing for a merchant seen once', () => {
    const spend: MerchantSpend = {
      direction: 'in',
      amount: 2100,
      currency: 'EUR',
      count: 2,
      from: '2025-11-01',
    };
    const income = render({transactionType: 'credit', amount: 1050}, false, {spend});
    expect(income.text('detail-merchant-label')).toBe('From this payer since November 2025');
    TestBed.resetTestingModule();
    const once = render({}, false, {spend: {...spend, direction: 'out', count: 1}});
    expect(once.text('detail-merchant-spend')).toBeNull();
  });
});
