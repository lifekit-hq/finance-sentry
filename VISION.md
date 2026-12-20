# finance-sentry vision

## Purpose

finance-sentry exists so that its owner never works out his wealth or his spending by hand. The only money decision left to him is whether to buy, sell or hold.
It turns the raw feeds of his banks, his broker and his crypto exchange into one trusted picture of his money, and it finds and judges the names that deserve a place in that picture.
It is headed for a public release, so every part must also work for people other than its owner.

## Who it serves

- The owner, first, reading on a phone. He needs the picture to be right and short, and the decision to stay his.
- Ledger, the advisor agent. It reads finance-sentry over MCP and proposes; finance-sentry computes, and Ledger never does.
- Other people who install it with their own accounts, later. They need generic detection, a licence and no owner-specific rules.

## Accepts

- A change that makes a figure the owner relies on more correct, more automatic or easier to read, or that removes a step he would otherwise do by hand, without adding a screen.
- A figure computed by one deterministic formula over stored provider data, graded when it cannot be computed honestly, and traceable to its inputs and to the finance model it serves.
- A feature that combines two or more sources, or the owner's own strategy, which no single platform knows.
- A connector that reads a bank, broker or exchange from a free source. Scraper upkeep is accepted as the price.
- A recommendation that the owner executes at his broker by hand, recorded with its price and reasoning and scored afterwards.
- Performance shown against the S&P 500 over a rolling 12 months and since inception, with underperformance stated as a fact.
- A layout copied from a mainstream finance app or taken from the shared lifekit-common components.
- Work that makes the product safe for other people: a licence, generic detection instead of owner-specific rules, reviewed legal pages.
- Gates, hooks and checks that keep the numbers right and keep agents inside these rules.

## Resists

- A figure with no traceable formula, one written by a model, or one from a free-form query. A chat or agent that answers money questions calls the curated tools, and says so when no tool can answer.
- A second definition of a concept (a transfer, a liability, a flow, a currency conversion), or a path that produces money figures outside these rules.
- A copy of a provider's own screen, or a clone of what a source already does well for its own domain. Link to it instead.
- A broker write credential, an automated or one-tap order, an automated rebalance, or a simulated or AI-run trading sleeve. Only the owner's explicit word reopens this.
- A paid data feed.
- A question that asks the owner to confirm anything except the trade itself.
- A new screen that no current page can carry, or a second surface that answers a question an existing one already answers.
- A layout invented locally where a shared component exists, or a page that jumps while the owner navigates, filters or waits for data.
- Budgets that the owner fills in by hand. A budget is estimated from past months automatically.
- Until Done, new work on research, radar, the Ledger companion, alerts, subscriptions, budgets and risk. Those get fixes only.
- Adding back a piece ticked for removal: the in-app Ledger chat; portfolio construction (its page, module and get_portfolio_gap tool); manual holdings, income sources, career timeline and tax profile; web push and problem reports; the Events page (the Events module stays for Ledger); research text chunks and the embeddings path; coverage memos and their daily job; budget overrides and the breach job (estimates stay); research and radar alerts (findings stay on their pages); and the .qwen, .github/agents and .github/prompts copies of the agent toolchains.

## Success

finance-sentry is Done when all three measures read true. Until then, aligned work is the work that reaches them.

1. Every account syncs unattended for 14 days in a row, read from the sync-health counter (#1623). A periodic bank re-consent that open-banking rules require does not reset the count, as long as the app warns the owner and the reconnect takes one tap. Any other manual reconnect or data fix does.
2. Every number on Home passes the calculation audit (docs/audits/calculation-audit-2026-12.md), checked by its known-answer tests (#1626).
3. The book-versus-S&P 500 comparison is live, with a since-inception row.

Nothing else counts toward Done. Discovery, budgets, subscriptions, the chat and the public release are aligned work that waits until after it.
After Done, the product takes fixes only, until the owner reopens one named feature at a time.
