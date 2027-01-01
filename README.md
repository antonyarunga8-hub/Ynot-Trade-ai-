# Ynot Trade AI

A multi-tenant web app for researching crypto markets, backtesting simple strategies and paper trading behind an independent risk engine.

**Status: version 0.2, early development.** It uses real market prices and simulated money. It cannot place real orders. There is no AI or machine learning in it yet. See the [roadmap](docs/roadmap.md) for what is built and what is not.

## What works today

- Accounts, organizations, invitations and five roles, with tenant isolation enforced by PostgreSQL
- Live quotes and price history for BTC, ETH and SOL from Coinbase Exchange, with source and age shown
- SMA, EMA, RSI and ATR indicators
- Backtests of two configurable strategies, with costs and a separate out-of-sample part
- Paper market and limit orders, positions and account value
- Saved strategies with fixed versions
- Paper-trading bots, each with its own account, limits and activity log
- Eight risk limits and a kill switch that every order must pass
- An append-only audit log, in-app guides, dark and light themes

## Run it on Windows

You need the .NET 10 SDK and Node.js 24 or later. From the project folder, run each line in order:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/dev-db.ps1 start
```

```powershell
npm --prefix web ci
```

Then start the API and the web app in two terminals:

```powershell
dotnet run --project src/Ynot.Api
```

```powershell
npm --prefix web run dev
```

Open <http://localhost:3000>. The first command downloads PostgreSQL 17 (24 MB, checksum verified) into `.local/`, generates passwords and creates the database. Stop the database with `scripts/dev-db.ps1 stop`.

## Test it

| Command | What it covers |
| --- | --- |
| `dotnet test --solution Ynot.slnx` | Domain rules, and the API against real PostgreSQL. Prices are synthetic fixtures. |
| `npm --prefix web run e2e` | The whole app in a browser with live prices, including accessibility checks. Needs internet. |
| `node scripts/check-docs.mjs` | Guide sections, links and screenshots |

To recapture the guide screenshots, set the `SNAPSHOTS` environment variable to `1` before the end-to-end run.

## Documentation

- [Repository audit](docs/audit.md)
- [Architecture](docs/architecture.md)
- [Security](docs/security.md)
- [Roadmap](docs/roadmap.md)
- [User guides](docs/guides/getting-started.md), also available under Help in the app
- [Contributing](CONTRIBUTING.md)

Trading carries a high risk of loss. Nothing here is financial advice.
