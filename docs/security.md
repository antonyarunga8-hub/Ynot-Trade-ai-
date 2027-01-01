# Security

## In place

| Control | Detail |
| --- | --- |
| Passwords | 12 to 128 characters, salted PBKDF2 hashes, 15-minute lock after five failures |
| Sessions | Random 256-bit token in an HttpOnly, SameSite=Strict cookie. Only its hash is stored. Ends after 12 hours or on sign-out. |
| Permissions | Checked by the server on every request. Endpoints need sign-in unless they opt out. |
| Tenant isolation | Application checks plus PostgreSQL row-level security |
| Cross-site requests | Strict cookie plus a required custom header |
| Rate limits | Per address for sign-in, per user elsewhere |
| Browser headers | Content Security Policy, no framing, no content sniffing |
| Secrets | None in the repository. Development passwords are generated locally. |
| CI | Build, tests, dependency audit and secret scan |

## Known gaps

Close these before anyone outside the team uses the app:

- No multi-factor sign-in, email verification or password reset.
- Registration reveals whether an email already has an account. Fixing that needs email sending.
- Members cannot be removed and roles cannot be changed in the app.
- The Content Security Policy allows inline scripts, which Next.js needs without per-request nonces.
- Behind a proxy, sign-in rate limits see the proxy's address and treat all visitors as one. Configure trusted forwarded headers when deploying.
- The app does not set up HTTPS, encrypted storage or backups. The hosting environment must provide them, and none has been chosen.
- No outside security review has been done.

## Broker credentials

The app stores none, and no code can reach a trading endpoint. Add encrypted storage, key rotation and a separate approval step before the first broker adapter.
