import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';

import {CategoryStore} from '../../../../shared/store/categories/categories.store';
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

function render(tx: Partial<GlobalTransactionDto> = {}, notSpending = false) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      {provide: CategoryStore, useValue: {labelMap: signal({TRANSFER_OUT: 'Transfer out'})}},
    ],
  });
  const fixture = TestBed.createComponent(TransactionDetailComponent);
  fixture.componentRef.setInput('tx', {...TX, ...tx});
  fixture.componentRef.setInput('notSpending', notSpending);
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
});
