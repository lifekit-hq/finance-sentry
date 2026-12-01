import {signal} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {type AsyncStatus} from '@lifekit-hq/core';
import {ASYNC_STATE_SHOW_DELAY_MS, type Nullable} from '@lifekit-hq/ui';
import {beforeEach, describe, expect, it, onTestFinished, vi} from 'vitest';

import {BOOK_VS_SPY_BASIS_NOTE} from '../../constants/book-performance/book-performance.constants';
import {
  type BookVsSpy,
  type BookVsSpyShort,
  type SustainedUnderperformance,
} from '../../models/book-performance/book-performance.model';
import {BookPerformanceStore} from '../../store/book-performance/book-performance.store';
import {BookVsSpyComponent} from './book-vs-spy.component';

const ONE_YEAR: BookVsSpy = {
  from: '2025-10-19',
  bookReturn: '+12.0%',
  benchmarkReturn: '+10.0%',
  qqqReturn: '+14.0%',
  headline: null,
};

describe('BookVsSpyComponent', () => {
  let store: {
    status: ReturnType<typeof signal<AsyncStatus>>;
    errorMessage: ReturnType<typeof signal<string>>;
    oneYear: ReturnType<typeof signal<Nullable<BookVsSpy>>>;
    oneYearUnmeasured: ReturnType<typeof signal<boolean>>;
    sinceInception: ReturnType<typeof signal<Nullable<BookVsSpy>>>;
    sinceInceptionServed: ReturnType<typeof signal<boolean>>;
    threeMonths: ReturnType<typeof signal<Nullable<BookVsSpyShort>>>;
    hasFigures: () => boolean;
    sustained: ReturnType<typeof signal<Nullable<SustainedUnderperformance>>>;
    load: ReturnType<typeof vi.fn>;
  };

  const render = (): HTMLElement => {
    const fixture = TestBed.createComponent(BookVsSpyComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  const renderAfterShowDelay = (): HTMLElement => {
    vi.useFakeTimers();
    onTestFinished(() => {
      vi.useRealTimers();
    });
    const fixture = TestBed.createComponent(BookVsSpyComponent);
    fixture.detectChanges();
    vi.advanceTimersByTime(ASYNC_STATE_SHOW_DELAY_MS);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  beforeEach(async () => {
    store = {
      status: signal<AsyncStatus>('success'),
      errorMessage: signal(''),
      oneYear: signal<Nullable<BookVsSpy>>(ONE_YEAR),
      oneYearUnmeasured: signal(false),
      sinceInception: signal<Nullable<BookVsSpy>>(null),
      sinceInceptionServed: signal(false),
      threeMonths: signal<Nullable<BookVsSpyShort>>({
        bookReturn: '-16.4%',
        benchmarkReturn: '-2.3%',
      }),
      hasFigures: () => !!(store.oneYear() ?? store.sinceInception() ?? store.threeMonths()),
      sustained: signal<Nullable<SustainedUnderperformance>>(null),
      load: vi.fn(),
    };
    await TestBed.configureTestingModule({imports: [BookVsSpyComponent]})
      .overrideComponent(BookVsSpyComponent, {
        set: {providers: [{provide: BookPerformanceStore, useValue: store}]},
      })
      .compileComponents();
  });

  const text = (el: HTMLElement, id: string) =>
    el.querySelector(`[data-testid="${id}"]`)?.textContent?.trim();

  const noFigures = () => {
    store.oneYear.set(null);
    store.sinceInception.set(null);
    store.threeMonths.set(null);
  };

  it('puts the 12 month book and SPY returns on one line from the common start date', () => {
    const el = render();

    expect(text(el, 'book-vs-spy-1y')).toContain('12 months, since 19 Oct 2025');
    expect(text(el, 'book-vs-spy-1y-returns')).toBe('+12.0% vs +10.0%');
  });

  it('adds QQQ over the same dates when it was measured', () => {
    expect(text(render(), 'book-vs-spy-1y-qqq')).toBe('QQQ +14.0%');
  });

  it('leaves QQQ out when it was not measured over the book window', () => {
    store.oneYear.set({...ONE_YEAR, qqqReturn: null});

    expect(render().querySelector('[data-testid="book-vs-spy-1y-qqq"]')).toBeNull();
  });

  it('renders nothing when no window was measured for both', () => {
    noFigures();

    expect(render().querySelector('[data-testid="book-vs-spy-1y"]')).toBeNull();
  });

  it('shows a placeholder while loading', () => {
    store.status.set('loading');

    const el = renderAfterShowDelay();

    expect(el.querySelector('cmn-skeleton')).not.toBeNull();
    expect(el.querySelector('[data-testid="book-vs-spy-1y"]')).toBeNull();
  });

  it('says the request failed and retries it, instead of reading as no window measured', () => {
    store.status.set('error');
    store.errorMessage.set('Failed to load the book against SPY.');
    noFigures();

    const el = render();

    expect(el.textContent).toContain('Failed to load the book against SPY.');
    expect(el.querySelector('[data-testid="book-vs-spy-1y"]')).toBeNull();
    const retry = Array.from(el.querySelectorAll('button')).find(b =>
      b.textContent?.includes('Retry')
    );
    retry?.click();
    expect(store.load).toHaveBeenCalledTimes(1);
  });

  describe('short brokerage history (1Y unmeasured, only 3M measured)', () => {
    beforeEach(() => {
      store.oneYear.set(null);
      store.oneYearUnmeasured.set(true);
    });

    it('says the 12 months are not measured yet instead of a "since" row', () => {
      const el = render();

      expect(text(el, 'book-vs-spy-1y')).toContain('12 months');
      expect(text(el, 'book-vs-spy-1y-unmeasured')).toBe('Not measured yet');
      expect(el.querySelector('[data-testid="book-vs-spy-1y-returns"]')).toBeNull();
      expect(el.textContent).not.toContain('since');
    });

    it('shows the 3M pair once, as the labelled context row', () => {
      const el = render();

      expect(text(el, 'book-vs-spy-3m')).toContain('3 months (context)');
      expect(text(el, 'book-vs-spy-3m-returns')).toBe('-16.4% vs -2.3%');
      expect(el.textContent?.match(/-16\.4% vs -2\.3%/g)).toHaveLength(1);
    });
  });

  describe('since inception (issue 1575)', () => {
    it('leaves the row out while the server serves no since-inception period', () => {
      expect(render().querySelector('[data-testid="book-vs-spy-inception"]')).toBeNull();
    });

    it('shows its own window when measured', () => {
      store.sinceInceptionServed.set(true);
      store.sinceInception.set({...ONE_YEAR, from: '2026-07-01', bookReturn: '+20.0%'});

      const el = render();

      expect(text(el, 'book-vs-spy-inception')).toContain('since inception, 1 Jul 2026');
      expect(text(el, 'book-vs-spy-inception-returns')).toBe('+20.0% vs +10.0%');
    });

    it('shows a window covered by several periods once, under since inception', () => {
      store.sinceInceptionServed.set(true);
      store.sinceInception.set({
        ...ONE_YEAR,
        from: '2025-12-05',
        bookReturn: '+20.0%',
        benchmarkReturn: '+15.0%',
      });
      store.oneYear.set(null);
      store.threeMonths.set(null);

      const el = render();

      expect(text(el, 'book-vs-spy-inception')).toContain('since inception, 5 Dec 2025');
      expect(el.textContent?.match(/\+20\.0% vs \+15\.0%/g)).toHaveLength(1);
      expect(el.querySelector('[data-testid="book-vs-spy-1y"]')).toBeNull();
      expect(el.querySelector('[data-testid="book-vs-spy-3m"]')).toBeNull();
    });

    it('says it is not measured yet when served without a measured window', () => {
      store.sinceInceptionServed.set(true);

      expect(text(render(), 'book-vs-spy-inception-unmeasured')).toBe('Not measured yet');
    });
  });

  describe('Home figures and their basis', () => {
    // Blocked case: a return figure without its basis note must fail this test. Allowed case: with it, it passes.
    it('names the basis under the returns, so no figure renders without it', () => {
      const el = render();

      expect(el.querySelector('[data-testid="book-vs-spy-1y-returns"]')).not.toBeNull();
      expect(text(el, 'book-vs-spy-basis')).toBe(BOOK_VS_SPY_BASIS_NOTE);
      expect(text(el, 'book-vs-spy-basis')).toContain('cash-inclusive time-weighted return');
      expect(text(el, 'book-vs-spy-basis')).toContain('SPY');
    });

    it('draws the basis note after every return figure', () => {
      const el = render();
      const basis = el.querySelector('[data-testid="book-vs-spy-basis"]');
      const lastFigure = el.querySelector('[data-testid="book-vs-spy-3m-returns"]');

      expect(
        lastFigure &&
          basis &&
          (lastFigure.compareDocumentPosition(basis) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0
      ).toBe(true);
    });

    it('shows the 12 month and 3 month context returns together', () => {
      const el = render();

      expect(text(el, 'book-vs-spy-1y-returns')).toBe('+12.0% vs +10.0%');
      expect(text(el, 'book-vs-spy-3m-returns')).toBe('-16.4% vs -2.3%');
    });

    it('leaves the 3 month row out when it was not measured, keeping the basis note', () => {
      store.threeMonths.set(null);
      const el = render();

      expect(el.querySelector('[data-testid="book-vs-spy-3m"]')).toBeNull();
      expect(text(el, 'book-vs-spy-basis')).toBe(BOOK_VS_SPY_BASIS_NOTE);
    });

    it('flags sustained underperformance only when the stored record says so', () => {
      expect(render().querySelector('[data-testid="book-vs-spy-sustained"]')).toBeNull();

      store.sustained.set({label: 'Equities'});
      expect(text(render(), 'book-vs-spy-sustained')).toContain('Equities');
    });

    it('renders no figure and no basis note when no window was measured', () => {
      noFigures();
      const el = render();

      expect(el.querySelector('[data-testid="book-vs-spy-basis"]')).toBeNull();
    });
  });
});
