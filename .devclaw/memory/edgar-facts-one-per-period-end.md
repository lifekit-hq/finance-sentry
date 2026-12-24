# EDGAR fundamentals arrive placed by their own duration

`SecEdgarService.FetchConceptAsync` parses every datapoint's `start`, so every duration fact carries
`PeriodStart`. Outside the cash-flow concepts it hands the merged facts to
`FiscalDurations.ReportedPeriods`, which places each fact by its own length, not by its `fp` tag:

- one quarter (91 days, give or take 20, so Kroger's 16-week first quarter of 111 days counts) is
  labelled Q1 to Q4 by where it starts inside its fiscal year;
- twelve months from a 10-K or 20-F is the year (FY);
- anything else, a 10-Q's year-to-date figure or its trailing twelve months, is dropped;
- an instant fact (no `start`) keeps the label EDGAR gave it.

Why: EDGAR tags each row with the `fp` of the filing it came from, not of the period. A 10-Q lists
its year-to-date figure and its discrete quarter under the same period end and `fp`, and a 10-K
can list each quarter of the year under `FY` (ACN revenue, `Unit/Fixtures/Edgar`). The old
`GroupBy((PeriodEnd, FiscalPeriod)).Last()` collapse kept whichever row came last, which for ACN
was the three-month figure tagged FY, so the year was lost.

The cash-flow concepts still go through `CashFlowMath.DiscretePeriods`, which differences the
year-to-date figures; both read quarter lengths from `FiscalDurations`.

A fiscal Q4 exists only inside the 10-K year. `FundamentalMath.SelectPeriods` derives it for
quarterly revenue only (the scorer reads that); `FundamentalMath.SelectMonitorPeriods` derives it
for every additive concept the thesis monitor reads (revenue, gross profit, operating income, net
income). EPS and ratios are not additive, so no Q4 is derived for them.

Mind the read window too: pairing a derived Q4 with the one a year earlier needs both years' Q1-Q3
AND both 10-Ks, so eight facts per concept was exactly the minimum and a filer one quarter into the
next year fell off the end of it. `LiveThesisTriggerEvaluator.MaxFundamentalsPerConcept` (the read
every trigger evaluation makes, monitor run and save-time guard alike) is 12 for that reason; the
chain clamps the request at 20.
