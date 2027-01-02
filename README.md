<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/brand/logo-primary-dark.svg">
    <img src="assets/brand/logo-primary.svg" alt="Ynot Trade AI" width="460">
  </picture>
</p>

<p align="center">Research crypto markets, test trading ideas and run paper-trading bots, all behind an independent risk engine.</p>

<p align="center">
  <a href="https://github.com/antonyarunga8-hub/Ynot-Trade-ai-/actions/workflows/ci.yml"><img src="https://github.com/antonyarunga8-hub/Ynot-Trade-ai-/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI status"></a>
</p>

<p align="center"><a href="docs/screenshots/README.md">Product tour</a> · <a href="#getting-started">Getting started</a> · <a href="docs/user-guides/README.md">User guides</a> · <a href="docs/architecture.md">Architecture</a> · <a href="docs/roadmap.md">Roadmap</a></p>

**Version 0.6, early development.** Prices are real and money is simulated. The app cannot place real orders. So far, no AI model has passed its checks on real prices, so none may trade.

![Markets page with a live Bitcoin price, indicators and a candlestick chart](assets/screenshots/market-research/markets.jpg)

## Overview

Trading ideas often look good until costs, luck and hindsight are taken out. Ynot Trade AI tests them honestly: on real prices, with fees, on periods the idea has never seen. What survives can run as a bot with simulated money, and every order still has to pass the risk engine.

## Vision

The goal is one platform for trading, research, education and running a trading business. Most of that is still planned. This README describes only what exists, unless it says otherwise.

## Capabilities

| Area | Status | What works today |
| --- | --- | --- |
| Market data | Working | Live BTC, ETH and SOL prices from Coinbase Exchange, history, four indicators |
| Paper trading | Working | Market and limit orders, positions, fees, account value |
| Risk management | Working | Eight limits and a kill switch, checked on every order |
| Strategy research | Working | Backtests with costs and an out-of-sample part, saved strategy versions |
| Trading bots | Working, paper only | Separate account, limits, history chart and activity log for each bot |
| Alerts | Working | Paused bots, refused orders, outages and loss limits, in the app and as browser notifications. No email yet. |
| AI models | Working | Two model types, walk-forward tests, six approval checks |
| Organizations | In progress | Sign-in, invitations, five roles, audit log. No password reset or MFA yet. |
| Stocks, ETFs, forex, commodities | Planned | Needs data provider accounts |
| Trading Academy | First course working | Four lessons on risk, costs and position size, server-marked checks and a practical on paper trades. Levels 0 to 7, certificates and the tutor are planned. |
| CRM, CMS, AI marketing | Planned | |
| Security operations, business analytics | Planned | |
| Subscriptions and billing | Planned | Needs a payment provider account |
| Mobile and desktop apps | Planned | The web app works on phones and can be installed |
| Live trading | Blocked on purpose | Needs legal and security review and the owner's approval |

## Screenshots

| Bots | AI models |
| --- | --- |
| ![Bots page with two running bots, results and an activity log](assets/screenshots/trading/bots.jpg) | ![AI models page with a model that failed its checks on real prices](assets/screenshots/ai-research/ai-models.jpg) |
| **Paper trading** | **Risk limits** |
| ![Paper trading page with account figures, an order form, a position and orders](assets/screenshots/trading/paper-trading.jpg) | ![Risk limits page with the kill switch and eight limits](assets/screenshots/risk-management/risk-limits.jpg) |

These are real screens with a test account. See the [product tour](docs/screenshots/README.md) and the [full index](assets/screenshots/SCREENSHOT_INDEX.md).

## Architecture

```mermaid
flowchart LR
  Browser --> Web[Next.js web app] --> API[ASP.NET Core API]
  API --> Trading[Trading service]
  Bots[Bot runner] --> Trading
  Trading --> Risk[Risk engine] -->|approved only| Paper[Paper broker]
  API --> Models[Model tests] --> Trainer[Python trainer]
  API --> Market[Coinbase Exchange prices]
  API --> DB[(PostgreSQL)]
```

Bots and models have no way around the risk engine. PostgreSQL keeps each organization's data apart. [Read the design decisions](docs/architecture.md).

## Technology

| Part | Built with |
| --- | --- |
| API and trading logic | .NET 10, ASP.NET Core, Dapper |
| Web app | Next.js 16, React 19, TypeScript, Lightweight Charts |
| Model trainer | Python 3.15, scikit-learn, FastAPI |
| Database | PostgreSQL 17 with row-level security |
| Tests | xUnit, pytest, Playwright, axe |

## Repository structure

| Path | Contents |
| --- | --- |
| `src/Ynot.Domain` | Risk engine, fills, indicators, backtests and model scoring |
| `src/Ynot.Api` | API, background services and database migrations |
| `ml` | Model trainer |
| `web` | Web app and browser tests |
| `tests` | Domain and API tests |
| `docs` | Guides, architecture, security, roadmap and brand guidelines |
| `assets` | Logo files and screenshots |
| `scripts` | Development database, brand files and documentation checks |

## Getting started

These steps are for Windows. You need the .NET 10 SDK and Node.js 24 or later. Python 3.15 is needed only to train AI models. From the project folder, run each line in order:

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

Open <http://localhost:3000> and create an organization. The first command downloads PostgreSQL 17 (24 MB, checksum verified) into `.local/`, generates passwords and creates the database. Stop it with `scripts/dev-db.ps1 stop`.

To train AI models, set up the trainer once:

```powershell
python -m venv ml/.venv
```

```powershell
ml/.venv/Scripts/python -m pip install --only-binary :all: -r ml/requirements.txt
```

Then start it in a third terminal:

```powershell
ml/.venv/Scripts/python -m uvicorn trainer:app --app-dir ml --host 127.0.0.1 --port 8090
```

## Configuration

Development needs none, because the database script writes its settings to `.local/`, which Git ignores. For other environments, set the variables listed under [Settings](docs/architecture.md#settings). Never commit their values.

## Integrations

| Service | Status |
| --- | --- |
| Coinbase Exchange public prices | Working. No account or key needed. |
| Brokers, payments, email, AI assistants | Not built. Each needs an account and the owner's approval. |

## Security

- Passwords are hashed, and sessions use HttpOnly cookies.
- The server checks roles on every request, and the database isolates organizations.
- Model results, trades and the audit log cannot be edited through the app.
- CI scans for secrets and known vulnerable packages.

Read the [full list and known gaps](docs/security.md) before letting anyone outside your team use it. To report a problem, see the [security policy](SECURITY.md).

## Testing

| Command | What it covers |
| --- | --- |
| `dotnet test --solution Ynot.slnx` | 133 domain and API tests, against real PostgreSQL with synthetic prices |
| `ml/.venv/Scripts/python -m pytest ml` | 6 trainer tests |
| `npm --prefix web run e2e` | 13 browser tests with live prices, including accessibility. Needs internet and the trainer set up. |
| `node scripts/check-docs.mjs` | Guides, links, logo files and screenshots |

CI runs all of these except the browser tests, which depend on live prices. Set `SNAPSHOTS=1` during the browser tests to retake the screenshots.

## Documentation

- [User guides](docs/user-guides/README.md), also in the app under Help
- [Architecture, settings and API](docs/architecture.md)
- [Security](docs/security.md)
- [Brand guidelines](docs/branding/BRAND_GUIDELINES.md)
- [First repository audit](docs/audit.md)

The [Academy lessons](docs/academy/README.md) are plain files that you can also read here.

## Deployment

The app is not deployed anywhere, and there are no containers or hosting scripts yet. It still needs HTTPS, backups and the fixes listed under [known gaps](docs/security.md#known-gaps). To prepare a database, set the connection settings and run the API with `--migrate`.

## Roadmap

Next are stop orders in paper trading, which the lessons already teach by hand. The [roadmap](docs/roadmap.md) shows all phases and what each still needs.

## Contributing

Work on a branch and open a pull request. Start with the [contribution guide](CONTRIBUTING.md).

## License

No license has been chosen, so all rights are reserved. Ask the owner before using this code.

## Disclaimer

Trading carries a high risk of loss. Backtests, model forecasts and simulated results do not predict future returns. Nothing here is financial advice.
