# Alerts

See problems with your bots and paper accounts without watching every page.

*Applies to version 0.7. Last reviewed 2 January 2027.*

## Who this is for

Everyone in an organization. All roles see the same alerts.

## Before you start

Alerts need no setup. They start as soon as you have a bot or a paper account that trades.

## Steps

1. Look for a number beside **Alerts** in the menu. It counts the alerts you have not read.
2. Open **Alerts** and read what happened.
3. Choose the bot's name to open it.
4. Choose **Mark all as read**.

![Alerts page with one new critical alert about a bot that the kill switch paused](../../assets/screenshots/trading/alerts.jpg)

*Captured from version 0.7 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Mark all as read | Clears the number for you only. Your colleagues keep theirs. |
| Turn on | Shows a browser notification for each new alert while the app is open in a tab |

## What to expect

| Level | When it appears |
| --- | --- |
| Critical | The system paused a bot, or an account reached its daily loss or drawdown limit |
| Warning | An account reached 80% of one of those limits |
| Critical | A stop order could not sell and was cancelled, so it no longer protects the position |
| Warning | A stop order sold |
| Warning | The risk engine refused a bot's order |
| Warning | A bot skipped a bar because of missing prices, too little history or too little cash |
| Warning | A bot could not get a price for over 10 minutes |
| Warning | The server was off, or did not run a bot, for over 5 minutes |

The same kind of skipped bar or refused order raises one alert per bot each UTC day. The bot's **Activity** list still shows every case. Short price outages raise no alert, because bots retry by themselves.

Loss limits are checked about every 30 seconds while an account holds something or has just traded.

## Common errors

| Message | Meaning |
| --- | --- |
| Your browser blocks notifications from this site | Allow notifications in the browser's site settings, then reload the page. |
| The server did not run this bot | The server or its computer was off or asleep. The bot made no decisions during that time. |

## Troubleshooting

If browser notifications do not appear, check that they are turned on here, that a tab with the app is open, and that your computer is not in a focus or do-not-disturb mode. Background tabs can show a notification up to a minute late. Some phones show none.

## Security and privacy

Only members of your organization can see its alerts. Nobody can edit or delete an alert through the app. Browser notifications come from the open page, so no outside notification service is used.

## Questions

**Can I get alerts by email?** Not yet. That needs an email sending account.

**Will I be told if the server stops?** Not while it is off. When it starts again, each running bot reports how long it was not run.

**Do alerts stop a bot?** No. The risk engine and the bot itself decide that. Alerts only tell you.

## Related guides

- [Bots](bots.md)
- [Risk limits](risk-limits.md)
- [Paper trading](paper-trading.md)
