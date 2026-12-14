# Vision

`finance-sentry` exists so that its owner never calculates his wealth or his spending by hand, and the only money decision left to him is whether to buy, sell or hold.
It serves the owner first, reading on a phone, and is built to become a product other people can use.
It turns the raw feeds of his banks, his broker and his crypto exchange into one trusted picture of his money, and finds and judges the names that deserve it next.
It owns exactly one thing: the cross-source picture of one person's money, and the decisions that follow from it.

## Every number is computed, graded and traceable

A figure comes from one deterministic formula over stored provider data, never from a model and never from a free-form query.
Every number on a screen traces to its formula, its inputs and the statement in the finance model it serves.
A figure that cannot be computed honestly says so with a quality grade; an unknown flow degrades a figure and is never guessed.
One definition exists per concept (a transfer, a liability, a flow, a currency conversion), and every reader uses it.
A path that can produce money figures outside these rules is removed, even when it is convenient.
A chat or agent that answers money questions calls the curated tools that follow these rules; it never writes its own query, and it says so when no tool can answer.

## Sources own the facts; finance-sentry owns the picture

The bank, the broker and the exchange are the source of truth for balances, transactions, positions and trades.
finance-sentry never clones what one platform already does well for its own domain; it links to that platform instead.
A feature belongs here when it needs two or more sources combined, or the owner's strategy that no platform knows.
Spending views such as subscriptions and budgets belong here because they merge every card and bank into one list.
A budget is estimated from past months automatically; the owner never fills one in by hand.
Data comes from free sources; scraper upkeep is the accepted price, and a paid feed is not the answer to it.

## It advises; it never moves money

finance-sentry recommends and the owner executes at his broker by hand.
No broker write credential, automated order, one-tap order or automated rebalance exists in the product, and none is planned; only the owner's explicit word reopens this.
There is no simulated or AI-run trading sleeve; Ledger's advice is judged by its scored recommendations, not by a portfolio of its own.
Everything before the decision is automated: discovery, analysis, thesis, watchlist, monitoring and the recommendation itself.
Discovery finds candidates without the owner naming them and keeps a capped coverage universe of up to about 100 names.
The owner is asked only to buy, sell or hold, never to confirm the steps that lead there.
A recommendation follows the written sell discipline: exit on a broken thesis, a risk breach or a better use of the capital, never on a price move alone.
Every recommendation is recorded with its price and reasoning, and scored afterwards.

## The S&P 500 is the bar

The book is brokerage plus crypto; bank balances are living money and stay out of portfolio math.
Performance is judged against the S&P 500 over a rolling 12 months and since inception.
Underperformance is a reportable fact, not something a screen softens.

## Fewer screens, borrowed patterns

Existing pages get better; new screens are the exception and need a reason no current page can carry.
Two surfaces that answer the same question fold into one.
Layouts and interactions are copied from mainstream finance apps and shared lifekit-common components, never invented locally.
Pages do not jump while the owner navigates, filters or waits for data.

## Built to be shown

finance-sentry is headed for a public release, and work that makes it safe for other people (a licence, generic detection instead of owner-specific rules, reviewed legal pages) is in scope.
The repo is also where its owner practises harness engineering; gates, hooks and checks that keep the numbers right and agents inside these rules are aligned work.

## Done

finance-sentry is done when every account syncs without the owner's help for 14 days in a row, every number on Home passes the formula audit, and the book-versus-S&P 500 comparison is live.
A periodic bank re-consent that open-banking rules require does not reset the 14 days, as long as the app warns the owner and the reconnect takes one tap; any other manual reconnect or data fix does.
Nothing else counts toward Done: discovery, budgets, subscriptions, the chat and the public release are aligned work that waits until after it.
After Done it takes fixes only, until the owner reopens it for one named feature at a time.

## Scope

finance-sentry is not a trading bot, not a budgeting app filled in by hand, and not a copy of the IBKR, Binance or Revolut screens.
It does not pay for data.
The investment model and its rules live in the owner's finance model; the numbers and theses live in finance-sentry's database.
Ledger, the advisor agent, reads finance-sentry over MCP and proposes; finance-sentry computes.

A change aligns when it makes a figure the owner relies on more correct, more automatic or easier to read, or removes a step he would otherwise do by hand, without adding a screen.
A change should be resisted when it adds a number without a traceable formula, duplicates a provider's own screen, moves money, asks the owner to confirm anything but the trade, or adds a surface nobody asked to read.
