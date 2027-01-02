# Contributing

- Work on a branch and open a pull request. Do not push to `main` or force-push.
- Never commit secrets. Local passwords live in `.local/`, which Git ignores.
- Applied migrations are never edited. Add a new numbered file in `src/Ynot.Api/Migrations`.
- A new tenant table needs an `org_id`, row-level security and a policy. A test fails without them.
- Never show a made-up, simulated or old price as live. Synthetic data belongs in tests only and must be labelled.
- Every order goes through `RiskEngine.Evaluate`. Do not add a path around it.
- Logo files come from `scripts/brand-assets.mjs`. Follow the [brand guidelines](docs/branding/BRAND_GUIDELINES.md).
- A feature is done when it has working code, tests, a guide and a real screenshot.
