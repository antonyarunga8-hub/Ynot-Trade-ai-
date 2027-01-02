# Architecture

One ASP.NET Core application, one PostgreSQL database and one Next.js web app. The brief recommends starting this way and splitting services out when load or a security boundary calls for it.

```mermaid
flowchart LR
  Browser --> Web[Next.js web app]
  Web -->|/api| API[ASP.NET Core API]
  API --> Trading[Trading service]
  Monitor[Background monitor] --> Trading
  Bots[Bot runner] --> Trading
  Bots --> Market
  Trading --> Risk[Risk engine]
  Risk -->|approved only| Paper[Paper broker]
  API --> Backtest[Backtest service]
  Trading --> Market[Market data adapter]
  Backtest --> Market
  API --> Models[Model service]
  Models --> Market
  Models -->|past rows only| Trainer[Python trainer]
  Market --> Coinbase[Coinbase Exchange public API]
  Trading --> DB[(PostgreSQL)]
  Backtest --> DB
```

## Parts

| Path | Responsibility |
| --- | --- |
| `src/Ynot.Domain` | Risk engine, fills, accounting, indicators and backtester. No network, database or clock access. |
| `src/Ynot.Api` | Sign-in, permissions, storage, market data, order workflow and the background monitor |
| `ml` | Python trainer. Stateless, with no database access, secrets or published ports. |
| `web` | User interface and in-app guides |
| `tests` | Domain tests, and API tests against a temporary PostgreSQL database |

## Main decisions

**The risk engine stands alone.** `RiskEngine.Evaluate` is a pure function of the order, price, policy and account state, all gathered by the server. It does not know who or what asked for the order. A future bot or model can only submit an order like anyone else. Missing or old data leads to a refusal.

**Orders on one account run in sequence.** The account row is locked while an order is checked and applied, so parallel orders cannot overspend. A client order ID makes retries safe.

**The database isolates tenants.** The API connects as a role that does not own the tables. Row-level security returns nothing until a transaction names its organization. Five narrow functions are the only cross-tenant reads. Four list work for the background services and one looks up an invitation by its hash.

**History is append-only.** The API role may insert into the audit log, executions, backtests, strategy versions, bot events, alerts and Academy attempts, but has no right to update or delete them.

**Money uses decimals.** Amounts are `decimal` in C# and `numeric(38,18)` in PostgreSQL. Only the Sharpe and Sortino ratios use floating point. The browser receives JSON numbers for display and does no accounting.

**Bots are ordinary customers of the trading service.** Each owns one paper account. The runner makes one decision per closed bar, and its order ID is fixed by bot, bar and side, so a crash or restart cannot repeat an order. Pausing takes the same account lock as ordering, so no order can follow a pause. A bot acts with the current rights of whoever started it. All state is in the database.

**Alerts are saved with the event they describe.** Both are written in one transaction. A unique key stops a lasting condition from repeating itself. Loss alerts use the same figures as the risk engine, at the moment it values the account. Read marks are kept per person.

**Academy checks are marked on the server.** Lesson texts are files in `docs/academy`, built into the API. Questions come from a seed made of the learner, lesson, version and attempt, so the server can mark them without storing them. The page gets answers only after marking. Progress is worked out from the attempts, and row-level security shows them only to the learner. The practical is marked from executions of paper orders that the learner placed.

**Account history is calculated, not stored.** It is rebuilt from executions and stored closing prices, so it has no gaps from downtime and always agrees with the trades. A time without a price is left out and counted.

**Strategy versions never change.** The API role can add versions but not edit them.

**Backtests avoid hindsight.** A signal from one bar's close trades at the next bar's open. Each run stores its settings, results and a fingerprint of the prices.

**Python only fits models.** Features, scoring, trading costs and live predictions are in C#, so training and live use share one implementation. The trainer gets past rows with labels and later rows without them, so it never sees an answer it is scored on. It returns plain numbers, never a pickled object, and training stops unless C# reproduces its predictions within 0.000001.

**Models must earn approval.** `ModelLab` scores each model walk-forward and leaves a gap between training and testing, so no training outcome overlaps the test. The required p-value is 0.05 divided by the number of scored attempts in the organization. A database trigger makes results final, and a constraint ties approval to the stored report. Bots check approval on every pass.

**Left out for now.** Redis, Kafka, TimescaleDB, ClickHouse, Temporal and similar tools have no workload to justify them yet. The single API process also holds a short in-memory price cache the order monitor, the bot runner and model training. Run one API process, because training progress is tracked in memory.

## API

With the API running in development, the OpenAPI description is at `http://localhost:5080/openapi/v1.json`. Requests that change data need the header `X-Ynot-Request: 1`.

## Settings

| Name | Purpose |
| --- | --- |
| `ConnectionStrings__App` | Database connection for the restricted `ynot_app` role |
| `ConnectionStrings__Migrator` | Connection for the owner role. Used at startup in development, or with `--migrate`. |
| `ConnectionStrings__TestAdmin` | Tests only. Creates and drops temporary databases. |
| `RateLimits__AuthPerMinute` | Sign-in and registration attempts per address each minute. Default 20. |
| `Trainer__Url` | Where the API finds the trainer. Default `http://127.0.0.1:8090/`. The trainer has no sign-in, so keep it on a private address. |
| `AllowedHosts` | Host names the API answers to. Default is localhost only. |
| `YNOT_SITE_URL` | Public address of the web app, used in link previews. Read when the web app is built. |
| `YNOT_API_URL` | Where the web app finds the API. Read when the web app is built. |
