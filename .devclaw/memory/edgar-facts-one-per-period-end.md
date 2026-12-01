# EDGAR fundamentals arrive as one fact per (period end, fiscal period)

`SecEdgarService.FetchConceptAsync` collapses every concept except the cash-flow ones with
`GroupBy((PeriodEnd, FiscalPeriod)).Select(g => g.Last())`. A 10-Q reports both the year-to-date
figure and the discrete three-month figure for the same period end under the same `fp`, so that
collapse keeps exactly one of them — the later row in EDGAR's array, which for the filers checked
(DUOL revenue, `Unit/Fixtures/Edgar`) is the discrete quarter. The year-to-date figure is gone by
the time any consumer sees the facts.

The datapoint's `start` is parsed only when `CashFlowMath.IsCashFlowConcept(concept)`, so
income-statement facts (revenue, net income, operating income, EPS) carry no `PeriodStart` at all
and a fact's own duration cannot be read off it.

So: deriving a period for an income-statement concept — a fiscal Q4, which only the 10-K covers —
cannot use the year-to-date differencing `CashFlowMath.DiscretePeriods` uses for capex and
operating cash flow. It has to work from the reported discrete quarters plus the FY fact. Mind the
read window too: the thesis monitor asks the chain for `MaxFundamentalsPerConcept` = 8 facts per
concept, which is about five quarters plus two years — barely enough to pair a derived Q4 with the
same quarter a year earlier.
