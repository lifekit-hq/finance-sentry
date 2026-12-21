# Finance Sentry

[![Release](https://img.shields.io/github/v/release/lifekit-hq/finance-sentry?sort=semver)](https://github.com/lifekit-hq/finance-sentry/releases)
[![Backend CI](https://github.com/lifekit-hq/finance-sentry/actions/workflows/backend-ci.yml/badge.svg)](https://github.com/lifekit-hq/finance-sentry/actions/workflows/backend-ci.yml)
[![Frontend CI](https://github.com/lifekit-hq/finance-sentry/actions/workflows/frontend-ci.yml/badge.svg)](https://github.com/lifekit-hq/finance-sentry/actions/workflows/frontend-ci.yml)
[![Deploy](https://github.com/lifekit-hq/finance-sentry/actions/workflows/deploy.yml/badge.svg)](https://github.com/lifekit-hq/finance-sentry/actions/workflows/deploy.yml)

Personal finance platform: bank, crypto and brokerage sync, with budgets, alerts and subscriptions.

Finance Sentry puts one owner's bank, crypto and brokerage accounts in one place: multi-currency net worth,
spending by category, subscriptions, budgets and alerts for unusual spend. An advisor agent can read the same
data over MCP. It does not place trades, hold a broker write credential or rebalance a portfolio; the owner
executes every trade by hand. It gives no financial, investment, tax or legal advice, and its feeds come from
free sources.

## Install

Docker and Docker Compose are the prerequisites. From a fresh clone:

```bash
cd docker && docker compose -f docker-compose.dev.yml up -d --build
```

The environment variables, the service map and the test and release commands are in
[docs/development.md](docs/development.md).

## Usage

With the stack up, the app is at http://localhost:4200 and the REST API's Swagger UI at
http://localhost:5001/swagger. Logs, rebuilds and the observability stack are covered in
[docs/development.md](docs/development.md).

## Status

| Capability | Tier |
| --- | --- |
| Bank sync: TrueLayer (EU/UK open banking) and Monobank, with cursor-based incremental transaction sync | production |
| Crypto and brokerage sync: Binance, Revolut X, Interactive Brokers and Inzhur (read-only) | production |
| Home and book vs S&P 500: multi-currency net worth, money flow, category breakdown, and the book against the S&P 500 over 12 months (the since-inception row is not yet live) | production |
| Ledger tools over MCP: the advisor agent reads balances, transactions, positions, sync health and research | production |
| Credential encryption: AES-256-GCM for all stored credentials | production |
| Subscription detection: merchant and cadence heuristic, installment-aware for Monobank | experimental |
| Budget tracking: spending per category, with budgets estimated from past months | experimental |
| Alerts: unusual spend detection and configurable thresholds | experimental |

Each capability carries its tier. **Production** means the owner uses it on live accounts. **Experimental**
means it is built and works, but has little use yet; it takes fixes only until Done (see [VISION.md](VISION.md)).
**Paper** means specified but not built.

## Not financial advice, no warranty

Finance Sentry is a personal tool that shows you information about your own money: balances, totals, scores, verdict
words (StrongBuy, Buy, Wait, Avoid, or NotScored; see the glossary in [CONTEXT.md](CONTEXT.md)) and AI-written text. None of it is financial, investment, tax or legal advice, and none of it
is a recommendation to buy, sell or hold anything. The app never places a trade. The software is provided as it is,
without warranty of any kind, under its licence; the data comes from third parties and can be late, wrong or missing.
Check anything that matters against the source.

If you run your own copy you are the operator of that instance. You are responsible for who you invite, for what you
tell them, and for complying with the laws that apply to you. The privacy notice (`/privacy`) and terms (`/terms`)
shipped in the app are templates written for the original owner's instance: they have had no legal review, so replace
the bracketed details and have them reviewed before you rely on them. The Ledger's verdicts and recommendations are
owner-only (they need the `ai.use` permission), and every place that shows one is labelled informational and not
advice.

Every person can download their own data (Settings → Your data, `GET /api/v1/account/export`): one JSON file of their
own rows, with no stored secrets. Its format is in [`docs/DATA_EXPORT_GUIDE.md`](docs/DATA_EXPORT_GUIDE.md).


## Contributing

Ask questions in [the issues](https://github.com/lifekit-hq/finance-sentry/issues). Pull requests are accepted;
see the [contributing guide](https://github.com/lifekit-hq/.github/blob/main/CONTRIBUTING.md) and the
[code of conduct](https://github.com/lifekit-hq/.github/blob/main/CODE_OF_CONDUCT.md). To report a
vulnerability, see [SECURITY](.github/SECURITY.md).

## License

[MIT](LICENSE) © 2026 Denys Sychov
