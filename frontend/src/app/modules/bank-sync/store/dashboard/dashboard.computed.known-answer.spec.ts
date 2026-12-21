import {provideHttpClient, withXhr} from '@angular/common/http';
import {provideHttpClientTesting} from '@angular/common/http/testing';
import {TestBed} from '@angular/core/testing';
import {provideApiBaseUrl} from '@lifekit-hq/core';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {
  type HistoryRange,
  type MonthlyFlow,
  type NetWorthSnapshotDto,
} from '../../models/dashboard/dashboard.model';
import {type NetWorthBridgeResponse} from '../../models/net-worth-bridge/net-worth-bridge.model';
import {NetWorthBridgeUtils} from '../../utils/net-worth-bridge.utils';
import {dashboardFor} from './dashboard.computed.fixtures';

// Issue 1626, rows 1, 3 to 6, 8 to 12 of docs/audits/calculation-audit-2026-12.md: each Home figure from one fixed
// set of snapshots and flows, with the expected value worked out by hand from docs/money-semantics.md sections 5, 7
// and 8. The flows are what the backend returns for the account and transaction set of
// HomeFlowFiguresKnownAnswerTests (UAH and EUR accounts, seed rates), so the two layers state one story.

function usdRow(
  month: string,
  currency: string,
  inflowUsd: number,
  outflowUsd: number
): MonthlyFlow {
  return {
    month,
    currency,
    inflow: inflowUsd,
    outflow: outflowUsd,
    net: inflowUsd - outflowUsd,
    inflowUsd,
    outflowUsd,
    netUsd: inflowUsd - outflowUsd,
  };
}

function splitDay(
  snapshotDate: string,
  cash: number,
  brokerageInvested: number,
  cryptoInvested: number
): NetWorthSnapshotDto {
  return {
    snapshotDate,
    bankingTotal: cash,
    brokerageTotal: brokerageInvested,
    cryptoTotal: cryptoInvested,
    totalNetWorth: cash + brokerageInvested + cryptoInvested,
    currency: 'USD',
    cashTotal: cash,
    brokerageInvested,
    cryptoInvested,
  };
}

describe('Home figures, known answers', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withXhr()),
        provideHttpClientTesting(),
        provideApiBaseUrl('http://localhost/api/v1'),
      ],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  describe('3M on 1 December: one set of days, 1 September to 1 December', () => {
    // The audit's production snapshots: 15,311 on 1 Sep and 14,680 on 1 Dec, with 19,169 on 1 Oct between.
    const history = [
      splitDay('2026-09-01', 5_311, 8_000, 2_000),
      splitDay('2026-10-01', 8_169, 8_500, 2_500),
      splitDay('2026-12-01', 4_680, 7_000, 3_000),
    ];
    // The window's flows by currency: 100,000 UAH salary = 2,400 USD and 250 EUR = 270 USD in; 17,500 UAH of
    // rent and groceries = 420 USD and a 50 EUR hold = 54 USD out. The internal transfer is in neither.
    const windowFlow = [usdRow('2026-11', 'UAH', 2_400, 420), usdRow('2026-11', 'EUR', 270, 54)];

    function home(range: HistoryRange = '3m') {
      vi.setSystemTime(new Date('2026-12-01T09:00:00.000Z'));
      return dashboardFor(
        {
          monthlyFlow: windowFlow,
          windowFlow,
          totalNetWorthUsd: 14_680,
          netWorthHistory: history,
        },
        range
      );
    }

    it('row 3: the change is 14,680 - 15,311 = -631, and -631 / 15,311 = -4.1%', () => {
      const c = home();

      expect(c.netWorthChangeFormatted()).toBe('-$631');
      expect(c.netWorthChangePercentFormatted()).toBe('-4.1%');
      expect(c.netWorthChangeDirection()).toBe(-1);
    });

    it('row 1: the hero reads the live net worth, 14,680', () => {
      expect(home().totalBalanceFormatted()).toBe('$14,680.00');
    });

    it('row 4: the chart stack tops each snapshot total, 15,311 then 19,169 then 14,680', () => {
      const c = home();

      expect(c.netWorthTrendPoints().map(p => p.value)).toEqual([15_311, 19_169, 14_680]);
    });

    it('row 5: "where it is" lists cash 4,680, brokerage 7,000 and crypto 3,000 on the last day', () => {
      const c = home();

      expect(c.allocation().map(r => [r.label, r.value])).toEqual([
        ['Cash', 4_680],
        ['Brokerage', 7_000],
        ['Crypto', 3_000],
      ]);
      expect(c.allocationSegments().reduce((sum, s) => sum + s.value, 0)).toBe(14_680);
      expect(c.allocationBelowZero()).toEqual([]);
    });

    it('row 9: Spent is 420 + 54 = 474', () => {
      expect(home().windowSpendingFormatted()).toBe('$474.00');
    });

    it('row 11: Income is 2,400 + 270 = 2,670', () => {
      expect(home().windowInflowFormatted()).toBe('$2,670.00');
    });

    it('row 12: Saved is (2,670 - 474) / 2,670 = 82.2%, shown as 82', () => {
      expect(home().windowSavingsRatePercent()).toBe(82);
    });

    it('row 10: no closed month ends before 1 September in the loaded history, so no "normal" is stated', () => {
      expect(home().windowSpendingVsUsual()).toBeNull();
    });
  });

  describe('month to date on 18 December: spending against the usual pace', () => {
    it('row 10: November spent 2,700 over 30 days = 90 a day; 18 days = 1,620; 1,900 spent is $280 above', () => {
      vi.setSystemTime(new Date('2026-12-18T09:00:00.000Z'));
      const c = dashboardFor(
        {
          monthlyFlow: [
            usdRow('2026-11', 'USD', 4_000, 2_700),
            usdRow('2026-12', 'USD', 4_000, 1_900),
          ],
          windowFlow: [usdRow('2026-12', 'USD', 4_000, 1_900)],
        },
        'mtd'
      );

      expect(c.windowSpendingFormatted()).toBe('$1,900.00');
      expect(c.windowSpendingVsUsual()).toBe('$280 above your normal');
    });

    it('row 12: the rate is withheld while income is under half the spending, 400 in against 1,900 out', () => {
      vi.setSystemTime(new Date('2026-12-18T09:00:00.000Z'));
      const c = dashboardFor(
        {
          monthlyFlow: [usdRow('2026-12', 'USD', 400, 1_900)],
          windowFlow: [usdRow('2026-12', 'USD', 400, 1_900)],
        },
        'mtd'
      );

      expect(c.windowSavingsRatePercent()).toBeNull();
    });
  });

  describe('why it moved, 1 September to 1 December', () => {
    const bridge: NetWorthBridgeResponse = {
      from: '2026-09-01',
      to: '2026-12-01',
      startValue: 15_311,
      endValue: 14_680,
      savings: 2_196,
      investmentReturn: -1_200,
      market: -1_200,
      income: 0,
      fees: 0,
      taxes: 0,
      fxTranslation: 0,
      revaluation: 0,
      newlyLinked: 0,
      unlinked: 0,
      residual: 0,
      residualAboveTolerance: false,
      quality: 'COMPLETE',
      reasons: [],
      currency: 'USD',
    };

    it('rows 6 to 8: saved +2,196, markets -1,200, change -631, and the gap -1,627 is named in the note', () => {
      const summary = NetWorthBridgeUtils.summary(bridge);

      expect(summary?.lines.map(l => [l.key, l.amount])).toEqual([
        ['savings', 2_196],
        ['investmentReturn', -1_200],
      ]);
      expect(summary?.change).toBe(-631);
      expect(summary?.changeNote).toContain('-$1,627');
    });

    it('row 8 agrees with row 3: the bridge change and the Change line both read -631 on the same days', () => {
      vi.setSystemTime(new Date('2026-12-01T09:00:00.000Z'));
      const c = dashboardFor(
        {
          monthlyFlow: [],
          netWorthHistory: [
            splitDay('2026-09-01', 5_311, 8_000, 2_000),
            splitDay('2026-12-01', 4_680, 7_000, 3_000),
          ],
        },
        '3m'
      );

      expect(NetWorthBridgeUtils.summary(bridge)?.change).toBe(-631);
      expect(c.netWorthChangeFormatted()).toBe('-$631');
    });
  });
});
