import {provideHttpClient, withXhr} from '@angular/common/http';
import {HttpTestingController, provideHttpClientTesting} from '@angular/common/http/testing';
import {signal} from '@angular/core';
import {type ComponentFixture, TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {API_BASE_URL} from '@lifekit-hq/core';
import {CmnWhatsNewService} from '@lifekit-hq/ui';

import {AlertsStore} from '../../../modules/alerts/store/alerts/alerts.store';
import {AuthStore} from '../../../modules/auth/store/auth.store';
import {APP_VERSION} from '../../../shared/constants/version/version.constants';
import {Permission} from '../../../shared/enums/permission/permission.enum';
import {MoreFactsStore} from '../store/more-facts.store';
import {MorePageComponent} from './more-page.component';

describe('MorePageComponent', () => {
  const logout = vi.fn();
  const open = vi.fn();
  const hasUnread = signal(false);

  let fixture: ComponentFixture<MorePageComponent>;

  const render = (permissions: string[]): HTMLElement => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withXhr()),
        provideHttpClientTesting(),
        {provide: API_BASE_URL, useValue: 'http://api.test'},
        // The shell provides it in the app, so the facts outlive one visit.
        MoreFactsStore,
        {
          provide: AuthStore,
          useValue: {
            permissions: signal(permissions),
            email: signal('me@test.dev'),
            fullName: signal('Ada Lovelace'),
            avatarInitials: signal('AL'),
            logout,
          },
        },
        {provide: AlertsStore, useValue: {unreadCount: signal(0)}},
        {provide: CmnWhatsNewService, useValue: {open, hasUnread, version: APP_VERSION}},
      ],
    });
    fixture = TestBed.createComponent(MorePageComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  const navLinks = (host: HTMLElement): (string | null)[] =>
    Array.from(host.querySelectorAll('[data-more-section="nav"] a')).map(link =>
      link.getAttribute('href')
    );

  const accountRow = (host: HTMLElement, label: string): HTMLElement | undefined =>
    Array.from(
      host.querySelectorAll<HTMLElement>(
        '[data-more-section="account"] a, [data-more-section="account"] button'
      )
    ).find(row => row.textContent?.includes(label));

  const navRows = (host: HTMLElement): string[] =>
    Array.from(host.querySelectorAll('[data-more-section="nav"] a')).map(
      link => link.textContent?.replace(/\s+/g, ' ').trim() ?? ''
    );

  // What each page's own endpoint answers mid-November: Transport past its estimate, five plans,
  // three watched names, two proposals and one thesis change waiting.
  const answerFacts = (failing: string[] = []): void => {
    const http = TestBed.inject(HttpTestingController);
    const answers: Record<string, object> = {
      'budgets/summary': {
        year: 2026,
        month: 11,
        items: [
          {category: 'GROCERIES', isOverBudget: false, estimate: 600, spent: 280},
          {category: 'TRANSPORT', isOverBudget: true, estimate: 120, spent: 135},
        ],
        totalEstimate: 720,
        totalSpent: 415,
        expectedMonthEnd: 830,
        hasEnoughHistory: true,
        historyMonthsUsed: 4,
        minHistoryMonths: 3,
        skippedMonths: [],
      },
      'subscriptions/summary': {
        combined: {monthly: 76.22, next12Months: 788.64, activeCount: 5},
        currency: 'USD',
      },
      'research/watchlist': [{ticker: 'PLTR'}, {ticker: 'MRNA'}, {ticker: 'ASML'}],
      'research/recommendations': {
        pending: [
          {id: 'rec-dram', ticker: 'DRAM'},
          {id: 'rec-aapl', ticker: 'AAPL'},
        ],
        decided: [{id: 'rec-nvda', ticker: 'NVDA'}],
      },
      'research/thesis-revisions': {pending: [{id: 'rev-cbrs'}], decided: []},
    };
    for (const [path, body] of Object.entries(answers)) {
      for (const request of http.match(r => new URL(r.url).pathname.endsWith(`/${path}`))) {
        if (failing.includes(path)) {
          request.flush(null, {status: 500, statusText: 'Server Error'});
        } else {
          request.flush(body);
        }
      }
    }
    fixture.detectChanges();
  };

  it('says one fact under each page past the phone tabs, as the agreed concept draws them', () => {
    const host = render([Permission.AiUse]);
    answerFacts();

    expect(navRows(host)).toEqual([
      'Budgets 1 over estimate',
      'Subscriptions $76.22 a month',
      'Watchlist 3 names',
      'Decisions 3 to review',
    ]);
  });

  it('leaves out the fact of a page whose read failed, and keeps the others', () => {
    const host = render([Permission.AiUse]);
    answerFacts(['subscriptions/summary']);

    expect(navRows(host)).toEqual([
      'Budgets 1 over estimate',
      'Subscriptions',
      'Watchlist 3 names',
      'Decisions 3 to review',
    ]);
  });

  it('reads no Decisions queue without the AI permission', () => {
    render([]);
    const http = TestBed.inject(HttpTestingController);

    http.expectNone(r => r.url.includes('research/recommendations'));
    http.expectNone(r => r.url.includes('research/thesis-revisions'));
  });

  it('links each nav item past the phone tabs', () => {
    expect(navLinks(render([Permission.AiUse]))).toEqual([
      '/budgets',
      '/subscriptions',
      '/watchlist',
      '/ledger/decisions',
    ]);
  });

  it('leaves out Decisions without the AI permission, as the sidebar does', () => {
    const links = navLinks(render([]));

    expect(links).not.toContain('/ledger/decisions');
  });

  it('keeps Settings out of the nav list and reaches it from the account card', () => {
    const host = render([]);

    expect(navLinks(host)).not.toContain('/settings');
    expect(accountRow(host, 'Settings')?.getAttribute('href')).toBe('/settings');
  });

  it('names the signed-in person at the head of the account card', () => {
    const identity = render([]).querySelector('[data-more-identity]');

    expect(identity?.textContent).toContain('Ada Lovelace');
    expect(identity?.textContent).toContain('me@test.dev');
  });

  it('signs out from the account card, labelled "Sign out"', () => {
    const row = accountRow(render([]), 'Sign out');

    expect(row).toBeDefined();
    row?.click();
    expect(logout).toHaveBeenCalledOnce();
  });

  it("opens the what's new panel from the account card", () => {
    accountRow(render([]), "What's new")?.click();

    expect(open).toHaveBeenCalledOnce();
  });

  it("marks What's new with a dot only while the release is unread", () => {
    expect(accountRow(render([]), "What's new")?.querySelector('.cmn-badge-indicator')).toBeNull();

    TestBed.resetTestingModule();
    hasUnread.set(true);

    expect(
      accountRow(render([]), "What's new")?.querySelector('.cmn-badge-indicator')
    ).not.toBeNull();
  });

  it('shows the running version', () => {
    const version = render([]).querySelector('[data-more-version]');

    expect(version?.textContent).toContain(`v${APP_VERSION}`);
  });
});
