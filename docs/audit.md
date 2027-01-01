# Repository audit, 1 January 2027

## Findings

| Area | Finding |
| --- | --- |
| GitHub repository | Public, with no branches or commits |
| Local folder | Empty, and not a Git repository |
| Existing code, schema, CI or infrastructure | None, so there was nothing to preserve |
| Machine | Windows 11, 16 GB of memory, 38 GB free disk |
| Already installed | Node 26, Python 3.15, Java 17, Rust |
| Missing | .NET SDK, PostgreSQL, Docker |
| GitHub CLI | Installed but not signed in, so repository settings and Actions permissions could not be read |

## Actions taken with the owner's approval

- Installed the .NET 10.0.405 SDK through winget.
- The official PostgreSQL installer could not be downloaded (HTTP 403 from EnterpriseDB). PostgreSQL 17.12 came from the Zonky project on Maven Central instead, checked against its published SHA-256.

## Decisions needed from the owner

- **Repository visibility.** The repository is public. Decide whether a commercial product should be.
- **License.** There is no license file, so by default nobody else may reuse the code.
- **Market data rights.** Review Coinbase's market data terms before offering the service to customers.
- **Legal review.** Live trading, signals and automated execution may need licences, depending on the country.
