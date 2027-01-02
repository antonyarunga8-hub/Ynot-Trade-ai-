# Screenshot index

Every image here comes from the running app. The browser tests took all but one. The exception, `trading/bot-history.jpg`, shows a test bot that traded live prices for about an hour, because a test is too short to build up a history. It was captured from commit `078625c`. Prices are live or historical data from Coinbase Exchange. Money is simulated, and the people and organization are test accounts.

All other images were captured on 2 January 2027 from commit `87cb367`, version 0.7. Each was then checked by eye for errors and private data.

| File | Feature | Shows | In README |
| --- | --- | --- | --- |
| [academy/overview.jpg](academy/overview.jpg) | Trading Academy | Four lessons passed by the test account, practical still open | No |
| [academy/lesson.jpg](academy/lesson.jpg) | Trading Academy | The position sizing lesson | No |
| [academy/check-result.jpg](academy/check-result.jpg) | Trading Academy | A failed check with explanations and revision links | No |
| [academy/practical.jpg](academy/practical.jpg) | Trading Academy | A practical marked from a finished paper trade | No |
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
| [trading/stop-order.jpg](trading/stop-order.jpg) | Paper trading | A stop order waiting below the current price | No |
| [trading/alerts.jpg](trading/alerts.jpg) | Alerts | A critical alert about a bot paused by the kill switch | No |
| [trading/bot-history.jpg](trading/bot-history.jpg) | Account history | A bot's value over time, with its trades in the activity list | No |
| [trading/bots.jpg](trading/bots.jpg) | Bots | Two running bots, results and an activity list | Yes |
| [trading/order-refused.jpg](trading/order-refused.jpg) | Order refusal | An order refused because the kill switch is on | No |
| [trading/paper-trading.jpg](trading/paper-trading.jpg) | Paper trading | Account figures, order form, a position and orders | Yes |

To retake them, run the browser tests with `SNAPSHOTS=1`, check each image, then update the date and commit above.

## Not captured, because not built

Dashboard, portfolio page, Trading Academy, CRM, CMS, AI marketing, content calendar, cybersecurity, business analytics, billing, and native mobile or desktop apps.
