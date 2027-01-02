# Screenshot index

The browser tests took every image here from the running app. Prices are live or historical data from Coinbase Exchange. Money is simulated, and the people and organization are test accounts.

All images were captured on 2 January 2027 from commit `2a4b23d`, version 0.4. Each was then checked by eye for errors and private data.

| File | Feature | Shows | In README |
| --- | --- | --- | --- |
| [administration/audit-log.jpg](administration/audit-log.jpg) | Audit log | Who did what and when, with details | No |
| [administration/team.jpg](administration/team.jpg) | Team | Invitation form and member list | No |
| [ai-research/ai-models.jpg](ai-research/ai-models.jpg) | AI models | A model trained on real prices, its verdict and six checks | Yes |
| [ai-research/backtests.jpg](ai-research/backtests.jpg) | Backtests | Account value chart and measures for both parts of the history | No |
| [ai-research/strategies.jpg](ai-research/strategies.jpg) | Strategies | A saved strategy with two versions | No |
| [authentication/create-organization.jpg](authentication/create-organization.jpg) | Registration | Form that creates an organization and its owner | No |
| [authentication/sign-in.jpg](authentication/sign-in.jpg) | Sign-in | Logo, product summary and sign-in form | No |
| [desktop/markets-light-theme.jpg](desktop/markets-light-theme.jpg) | Light theme | Markets page in the light theme | No |
| [documentation/in-app-guide.jpg](documentation/in-app-guide.jpg) | Help | The Risk limits guide opened inside the app | No |
| [market-research/markets.jpg](market-research/markets.jpg) | Markets | Live price, indicators and candlestick chart | Yes |
| [mobile/bots.jpg](mobile/bots.jpg) | Bots on a phone | Bot list at 375 pixels wide | No |
| [mobile/markets.jpg](mobile/markets.jpg) | Markets on a phone | Live price and chart at 375 pixels wide | No |
| [risk-management/kill-switch-on.jpg](risk-management/kill-switch-on.jpg) | Kill switch | Trading stopped and open orders cancelled | No |
| [risk-management/risk-limits.jpg](risk-management/risk-limits.jpg) | Risk limits | Kill switch and eight limits | Yes |
| [trading/bots.jpg](trading/bots.jpg) | Bots | Two running bots, results and an activity list | Yes |
| [trading/order-refused.jpg](trading/order-refused.jpg) | Order refusal | An order refused because the kill switch is on | No |
| [trading/paper-trading.jpg](trading/paper-trading.jpg) | Paper trading | Account figures, order form, a position and orders | Yes |

To retake them, run the browser tests with `SNAPSHOTS=1`, check each image, then update the date and commit above.

## Not captured, because not built

Dashboard, portfolio page, Trading Academy, CRM, CMS, AI marketing, content calendar, cybersecurity, business analytics, billing, and native mobile or desktop apps.
