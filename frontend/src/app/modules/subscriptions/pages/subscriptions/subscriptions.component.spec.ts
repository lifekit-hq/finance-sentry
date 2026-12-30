import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {provideRouter, Router} from '@angular/router';
import {ASYNC_STATE_SHOW_DELAY_MS, CmnDialogService, CmnDrawerService} from '@lifekit-hq/ui';
import {of, Subject} from 'rxjs';
import {onTestFinished} from 'vitest';

import {environment} from '../../../../../environments/environment';
import {ConnectivityService} from '../../../../shared/services/connectivity.service';
import {type FxImpact} from '../../models/fx-impact/fx-impact.model';
import {type Subscription} from '../../models/subscription/subscription.model';
import {SubscriptionsService} from '../../services/subscriptions.service';
import {SubscriptionsStore} from '../../store/subscriptions/subscriptions.store';
import {SubscriptionsComponent} from './subscriptions.component';
import {NO_ACTIVE_SUBSCRIPTIONS_COPY} from './subscriptions.constants';

describe('SubscriptionsComponent', () => {
  it('routes the dismiss menu action through the confirmation dialog', () => {
    TestBed.configureTestingModule({});
    const component = TestBed.runInInjectionContext(() =>
      Object.create(SubscriptionsComponent.prototype)
    ) as SubscriptionsComponent;
    const dismiss = vi.spyOn(component, 'dismiss').mockImplementation(() => undefined);
    const sub = {id: 's1', merchantName: 'Netflix'} as unknown as Subscription;

    component.onSubscriptionAction('dismiss', sub);
    component.onSubscriptionAction('other', sub);

    expect(dismiss).toHaveBeenCalledTimes(1);
    expect(dismiss).toHaveBeenCalledWith(sub);
  });

  it('routes the link menu action to the transaction picker for a subscription and an installment', () => {
    TestBed.configureTestingModule({});
    const component = TestBed.runInInjectionContext(() =>
      Object.create(SubscriptionsComponent.prototype)
    ) as SubscriptionsComponent;
    const openLink = vi.spyOn(component, 'openLink').mockImplementation(() => undefined);
    const sub = {id: 's1', merchantName: 'Netflix'} as unknown as Subscription;

    component.onSubscriptionAction('link', sub);
    component.onInstallmentAction('link', sub);

    expect(openLink).toHaveBeenCalledTimes(2);
    expect(openLink).toHaveBeenCalledWith(sub);
  });

  it('offers Link transaction only on rows that follow no charges', () => {
    TestBed.configureTestingModule({});
    const component = TestBed.runInInjectionContext(() =>
      Object.create(SubscriptionsComponent.prototype)
    ) as SubscriptionsComponent;

    const ids = (items: {id: string}[]) => items.map(i => i.id);

    const row = {isManual: false, merchantName: 'Netflix'};

    expect(ids(component.subscriptionMenuItems({...row, isTracked: true}))).not.toContain('link');
    expect(ids(component.subscriptionMenuItems({...row, isTracked: false}))).toContain('link');
    expect(ids(component.installmentMenuItems({...row, isTracked: true}))).not.toContain('link');
    expect(ids(component.installmentMenuItems({...row, isTracked: false}))).toContain('link');
  });

  it('offers View charges only on rows whose name the ledger search can find', () => {
    TestBed.configureTestingModule({});
    const component = TestBed.runInInjectionContext(() =>
      Object.create(SubscriptionsComponent.prototype)
    ) as SubscriptionsComponent;
    const ids = (items: {id: string}[]) => items.map(i => i.id);
    const detected = {isManual: false, merchantName: 'Netflix'};
    const manual = {isManual: true, merchantName: 'Car loan'};

    for (const isTracked of [true, false]) {
      expect(ids(component.subscriptionMenuItems({...detected, isTracked}))).toContain('charges');
      expect(ids(component.installmentMenuItems({...detected, isTracked}))).toContain('charges');
      expect(ids(component.subscriptionMenuItems({...manual, isTracked}))).not.toContain('charges');
      expect(ids(component.installmentMenuItems({...manual, isTracked}))).not.toContain('charges');
    }
  });

  it('opens the ledger searched by merchant from the View charges action', () => {
    TestBed.configureTestingModule({providers: [provideRouter([])]});
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const component = TestBed.runInInjectionContext(() => {
      const c = Object.create(SubscriptionsComponent.prototype) as {router: Router};
      c.router = TestBed.inject(Router);
      return c as unknown as SubscriptionsComponent;
    });
    const sub = {id: 's1', merchantName: 'Netflix', isManual: false} as unknown as Subscription;

    component.onSubscriptionAction('charges', sub);
    component.onInstallmentAction('charges', sub);

    expect(navigate).toHaveBeenCalledTimes(2);
    expect(navigate).toHaveBeenCalledWith(['/transactions'], {queryParams: {q: 'Netflix'}});
  });

  it('does not navigate for a row with no searchable name', () => {
    TestBed.configureTestingModule({providers: [provideRouter([])]});
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const component = TestBed.runInInjectionContext(() => {
      const c = Object.create(SubscriptionsComponent.prototype) as {router: Router};
      c.router = TestBed.inject(Router);
      return c as unknown as SubscriptionsComponent;
    });

    component.viewCharges({isTracked: true, isManual: true, merchantName: 'Car loan'});

    expect(navigate).not.toHaveBeenCalled();
  });

  it('sorts through the store when a sort menu item is chosen', () => {
    TestBed.configureTestingModule({});
    const component = TestBed.runInInjectionContext(() =>
      Object.create(SubscriptionsComponent.prototype)
    ) as SubscriptionsComponent;
    const setSort = vi.spyOn(component, 'setSort').mockImplementation(() => undefined);

    component.onSortSelect('amount');

    expect(setSort).toHaveBeenCalledWith('amount');
  });
});

const NO_FX_IMPACT: FxImpact = {
  baseCurrency: 'EUR',
  plans: [],
  totals: {paidSaving: 0, remainingSaving: 0, totalSaving: 0, hasUnknownRemainder: false},
};

describe('SubscriptionsComponent async states', () => {
  const NETFLIX = {
    id: 's1',
    merchantName: 'Netflix',
    cadence: 'monthly',
    monthlyEquivalent: 10,
    currency: 'EUR',
    nextExpectedDate: '2026-09-01',
    status: 'active',
    kind: 'subscription',
    isManual: false,
    isTracked: true,
  } as unknown as Subscription;

  function render(
    overrides: {
      isLoading?: boolean;
      loadErrorMessage?: string;
      subscriptions?: Subscription[];
      activeSubscriptions?: Subscription[];
      hasInsufficientHistory?: boolean;
      offline?: boolean;
      installments?: Subscription[];
      completed?: Subscription[];
      dismissed?: Subscription[];
      fxImpact?: FxImpact;
    } = {}
  ) {
    const subscriptions = overrides.subscriptions ?? [];
    const store = {
      isLoadLoading: signal(overrides.isLoading ?? false),
      loadErrorMessage: signal(overrides.loadErrorMessage ?? ''),
      subscriptions: signal(subscriptions),
      hasInsufficientHistory: signal(overrides.hasInsufficientHistory ?? false),
      addAlertMessage: signal(''),
      summary: signal(null),
      sort: signal('date'),
      activeSections: signal(
        subscriptions.length > 0 ? [{id: 'later', label: 'Later', items: subscriptions}] : []
      ),
      activeSubscriptions: signal(overrides.activeSubscriptions ?? subscriptions),
      activeInstallments: signal<Subscription[]>(overrides.installments ?? []),
      sortedInstallments: signal<Subscription[]>(overrides.installments ?? []),
      completedInstallments: signal<Subscription[]>(overrides.completed ?? []),
      dismissedSubscriptions: signal<Subscription[]>(overrides.dismissed ?? []),
      sortedDismissed: signal<Subscription[]>(overrides.dismissed ?? []),
      load: vi.fn(),
      restore: vi.fn(),
    };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        {provide: CmnDialogService, useValue: {open: vi.fn()}},
        // Below 1280px the page opens a row's detail in the drawer; the detail has its own spec.
        {
          provide: CmnDrawerService,
          useValue: {
            open: vi.fn(() => ({
              beforeClose$: new Subject<void>(),
              afterClosed: () => new Subject<void>(),
              close: vi.fn(),
            })),
          },
        },
        {provide: ConnectivityService, useValue: {offline: signal(overrides.offline ?? false)}},
        {
          provide: SubscriptionsService,
          useValue: {getFxImpact: () => of(overrides.fxImpact ?? NO_FX_IMPACT)},
        },
      ],
    });
    TestBed.overrideComponent(SubscriptionsComponent, {
      set: {providers: [{provide: SubscriptionsStore, useValue: store}]},
    });
    const fixture = TestBed.createComponent(SubscriptionsComponent);
    fixture.detectChanges();
    return {fixture, store, host: fixture.nativeElement as HTMLElement};
  }

  function retryButton(host: HTMLElement) {
    return Array.from(host.querySelectorAll('button')).find(b => b.textContent?.trim() === 'Retry');
  }

  it('shows a skeleton instead of the empty copy while the first load runs', () => {
    vi.useFakeTimers();
    onTestFinished(() => {
      vi.useRealTimers();
    });
    const {fixture, host} = render({isLoading: true});
    vi.advanceTimersByTime(ASYNC_STATE_SHOW_DELAY_MS);
    fixture.detectChanges();

    expect(host.querySelector('[data-testid="subscriptions-skeleton"]')).not.toBeNull();
    expect(host.textContent).not.toContain('No active subscriptions yet');
  });

  it('shows the load error, never the empty copy, and reloads on Retry', () => {
    const {host, store, fixture} = render({loadErrorMessage: 'Failed to load subscriptions.'});

    expect(host.textContent).toContain('Failed to load subscriptions.');
    expect(host.textContent).not.toContain('No active subscriptions yet');

    retryButton(host)?.click();
    fixture.detectChanges();

    expect(store.load).toHaveBeenCalledTimes(1);
  });

  it('shows the empty state when nothing is tracked', () => {
    const {host} = render();

    expect(host.textContent).toContain('No active subscriptions yet');
    expect(host.textContent).toContain(
      'Recurring charges show up here once they are detected, or add one yourself.'
    );
  });

  it('opens the add dialog from the empty state', () => {
    const {host, fixture} = render();
    const openAdd = vi
      .spyOn(fixture.componentInstance, 'openAdd')
      .mockImplementation(() => undefined);

    Array.from(host.querySelectorAll('button'))
      .find(b => b.textContent?.trim() === 'Add subscription')
      ?.click();

    expect(openAdd).toHaveBeenCalledOnce();
  });

  it('keeps the rows under the load error when a reload fails while offline', () => {
    const {host} = render({
      subscriptions: [NETFLIX],
      loadErrorMessage: 'Failed to load subscriptions.',
      offline: true,
    });

    expect(host.textContent).toContain('Failed to load subscriptions.');
    expect(host.textContent).toContain('Netflix');
  });

  it('says there is nothing active when only installments or dismissed rows are tracked', () => {
    const {host} = render({subscriptions: [NETFLIX], activeSubscriptions: []});

    expect(host.textContent).toContain(NO_ACTIVE_SUBSCRIPTIONS_COPY.message);
    expect(host.textContent).toContain(NO_ACTIVE_SUBSCRIPTIONS_COPY.subMessage);
  });

  it('explains the missing history instead of the empty state when there is too little', () => {
    const {host} = render({hasInsufficientHistory: true});

    expect(host.textContent).toContain('Not enough transaction history');
    expect(host.textContent).not.toContain('Recurring charges show up here');
  });

  describe('latest price change', () => {
    const withChange = (oldAmount: number, newAmount: number, changePercent: number) =>
      ({
        ...NETFLIX,
        latestPriceChange: {oldAmount, newAmount, changePercent, chargeDate: '2026-06-15'},
      }) as unknown as Subscription;

    const line = (host: HTMLElement) => host.querySelector('[data-testid="price-change"]');

    it('flags an increase with its percent and date, and names both amounts on hover', () => {
      const {host} = render({subscriptions: [withChange(9.99, 12.99, 30.03)]});

      const el = line(host);
      expect(el?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Up 30% · 15 Jun');
      expect(el?.classList.contains('text-status-warning')).toBe(true);
      expect(el?.getAttribute('title')).toBe('Was €9.99, now €12.99');
    });

    it('shows a decrease as a positive percent in the success colour', () => {
      const {host} = render({subscriptions: [withChange(12.99, 9.99, -23.09)]});

      const el = line(host);
      expect(el?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Down 23% · 15 Jun');
      expect(el?.classList.contains('text-status-success')).toBe(true);
    });

    it('shows nothing for a subscription that never changed price', () => {
      const unchanged: Subscription = {...NETFLIX, latestPriceChange: null};
      const {host} = render({subscriptions: [unchanged]});

      expect(line(host)).toBeNull();
    });
  });

  it('lists the subscriptions once loaded', () => {
    const {host} = render({subscriptions: [NETFLIX]});

    expect(host.textContent).toContain('Netflix');
    expect(host.querySelector('[data-testid="subscriptions-skeleton"]')).toBeNull();
    expect(host.textContent).not.toContain('No active subscriptions yet');
  });

  // FIS-153 (the FIS-116 concept): a row never leaves the page; it opens its detail, the sheet below
  // 1280px, and the actions the row's menu held move into that detail.
  describe('row and detail', () => {
    const SPOTIFY: Subscription = {
      id: 's2',
      merchantName: 'Spotify',
      cadence: 'monthly',
      averageAmount: 11.99,
      lastKnownAmount: 11.99,
      monthlyEquivalent: 11.99,
      currency: 'EUR',
      lastChargeDate: '2026-08-22',
      nextExpectedDate: '2026-09-22',
      status: 'active',
      occurrenceCount: 9,
      kind: 'subscription',
      termCount: null,
      endDate: null,
      startDate: null,
      remainingPayments: null,
      isManual: false,
      isTracked: true,
      latestPriceChange: null,
      category: 'entertainment',
      iconId: null,
    };
    const DISMISSED: Subscription = {
      ...SPOTIFY,
      id: 's3',
      merchantName: 'Audible',
      status: 'dismissed',
    };
    const DONE: Subscription = {
      ...SPOTIFY,
      id: 'i1',
      merchantName: 'Laptop',
      kind: 'installment',
      status: 'completed',
      termCount: 12,
      occurrenceCount: 12,
      remainingPayments: 0,
    };

    const rowButton = (host: HTMLElement, name: string) =>
      Array.from(host.querySelectorAll<HTMLElement>('[data-testid="subscription-row"]'))
        .find(row => row.textContent?.includes(name))
        ?.querySelector<HTMLButtonElement>('button');

    it('opens a row in the sheet below 1280px, the whole row one button', () => {
      const {fixture, host} = render({subscriptions: [SPOTIFY]});
      const drawer = TestBed.inject(CmnDrawerService) as unknown as {
        open: ReturnType<typeof vi.fn>;
      };
      const row = host.querySelector('[data-testid="subscription-row"]');

      expect(row?.querySelectorAll('button')).toHaveLength(1);
      rowButton(host, 'Spotify')?.click();
      fixture.detectChanges();

      expect(fixture.componentInstance.selected()?.row.id).toBe('s2');
      expect(drawer.open).toHaveBeenCalledWith(
        expect.anything(),
        expect.objectContaining({title: 'Subscription'})
      );
    });

    it('says the cadence and the next charge as separate facts', () => {
      const {host} = render({subscriptions: [SPOTIFY]});

      const facts = Array.from(
        host.querySelectorAll('[data-testid="subscription-row"] [data-testid="row-facts"] span')
      ).map(fact => fact.textContent?.trim());
      expect(facts).toEqual(['Monthly', 'next 22 Sept']);
    });

    it('offers Restore for a dismissed row and Delete for a finished installment', () => {
      const {fixture} = render({
        subscriptions: [SPOTIFY],
        dismissed: [DISMISSED],
        completed: [DONE],
      });
      const cmp = fixture.componentInstance;
      const ids = (id: string) => {
        const listed = cmp.listed().find(item => item.row.id === id);
        if (!listed) {
          throw new Error(`no listed row ${id}`);
        }
        return cmp.actions(listed).map(item => item.id);
      };

      expect(ids('s2')).toEqual(['charges', 'dismiss']);
      expect(ids('s3')).toEqual(['restore']);
      expect(ids('i1')).toEqual(['delete']);
    });

    it('restores a dismissed row from its detail', () => {
      const {fixture, store} = render({subscriptions: [SPOTIFY], dismissed: [DISMISSED]});

      fixture.componentInstance.onAction('restore', DISMISSED);

      expect(store.restore).toHaveBeenCalledWith('s3');
    });

    it('steps through every section with the arrow keys and stops at the last', () => {
      const {fixture, host} = render({subscriptions: [SPOTIFY], dismissed: [DISMISSED]});
      const cmp = fixture.componentInstance;

      rowButton(host, 'Spotify')?.click();
      cmp.step(1);
      expect(cmp.selected()?.row.id).toBe('s3');
      cmp.step(1);
      expect(cmp.selected()?.row.id).toBe('s3');
      cmp.step(-1);
      expect(cmp.selected()?.row.id).toBe('s2');
    });
  });

  describe('exchange-rate insight', () => {
    const FX_PLAN: FxImpact = {
      baseCurrency: 'EUR',
      plans: [
        {
          id: 'i1',
          merchant: 'Mortgage',
          kind: 'installment',
          currency: 'UAH',
          paymentNative: 14060.96,
          signingDate: '2024-05-01',
          signingDateIsObserved: false,
          signingUnitsPerBase: 39.52,
          currentUnitsPerBase: 44.54,
          paymentCostAtSigning: 355.84,
          paymentCostNow: 315.68,
          costChangePercent: -11.29,
          paymentsMade: 28,
          paymentsRemaining: 20,
          remainingCostAtSigningRate: 7116.8,
          remainingCostAtTodayRate: 6313.6,
          remainingSaving: 803.2,
          paidSaving: 321.4,
          rates: [
            {date: '2024-05-01', unitsPerBase: 39.52},
            {date: '2026-11-05', unitsPerBase: 44.54},
          ],
        },
      ],
      totals: {
        paidSaving: 321.4,
        remainingSaving: 803.2,
        totalSaving: 1124.6,
        hasUnknownRemainder: false,
      },
    };

    it('appears, with its toggle, when a foreign-currency plan exists', () => {
      const {host} = render({subscriptions: [NETFLIX], fxImpact: FX_PLAN});

      expect(host.querySelector('[data-testid="fx-impact-widget"]')).not.toBeNull();
      expect(host.querySelector('[data-testid="fx-impact-toggle"]')).not.toBeNull();
      expect(host.querySelectorAll('[data-testid="fx-impact-plan"]')).toHaveLength(1);
    });

    it('leaves the page untouched, toggle included, when no such plan exists', () => {
      const {host} = render({subscriptions: [NETFLIX]});

      expect(host.querySelector('[data-testid="fx-impact-widget"]')).toBeNull();
      expect(host.querySelector('[data-testid="fx-impact-toggle"]')).toBeNull();
    });
  });

  describe('row avatar', () => {
    const iconUrlOf = (host: HTMLElement) =>
      host.querySelector('[data-testid="merchant-icon"] img')?.getAttribute('src');

    it('shows the curated merchant icon, served by our API, on a subscription row', () => {
      const {host} = render({subscriptions: [{...NETFLIX, iconId: 7, category: 'ENTERTAINMENT'}]});

      expect(iconUrlOf(host)).toBe(`${environment.apiBaseUrl}/subscriptions/icons/7`);
      expect(host.querySelector('[data-testid="category-icon"]')).toBeNull();
    });

    it('shows the same merchant icon on an installment row', () => {
      const installment: Subscription = {...NETFLIX, id: 'i1', kind: 'installment', iconId: 7};
      const {host} = render({subscriptions: [NETFLIX], installments: [installment]});

      expect(iconUrlOf(host)).toBe(`${environment.apiBaseUrl}/subscriptions/icons/7`);
    });

    it('falls back to the category icon when no merchant matched', () => {
      const {host} = render({
        subscriptions: [{...NETFLIX, iconId: null, category: 'ENTERTAINMENT'}],
      });

      expect(host.querySelector('[data-testid="merchant-icon"]')).toBeNull();
      expect(host.querySelector('[data-testid="category-icon"]')).not.toBeNull();
    });

    it('keeps the plain initial when there is neither a merchant icon nor a category icon', () => {
      const {host} = render({subscriptions: [{...NETFLIX, iconId: null, category: null}]});

      expect(host.querySelector('[data-testid="merchant-icon"]')).toBeNull();
      expect(host.querySelector('[data-testid="category-icon"]')).toBeNull();
      expect(host.textContent).toContain('N');
    });

    it('shows the initial, not a broken image, when the icon fails to load', () => {
      const {fixture, host} = render({subscriptions: [{...NETFLIX, iconId: 7}]});

      host.querySelector('[data-testid="merchant-icon"] img')?.dispatchEvent(new Event('error'));
      fixture.detectChanges();

      expect(host.querySelector('[data-testid="merchant-icon"] img')).toBeNull();
      expect(host.querySelector('[data-testid="merchant-icon"]')?.textContent).toContain('N');
    });
  });
});
