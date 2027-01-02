# Bots

Let a saved strategy trade by itself with simulated money.

*Applies to version 0.4. Last reviewed 2 January 2027.*

## Who this is for

Traders, administrators and owners can run bots. Other roles can watch.

## Before you start

Save a strategy first. Read the risk limits guide so you know what can stop an order.

## Steps

1. Open **Bots** and choose **New bot**.
2. Choose the strategy version, market, timeframe and starting cash, then choose **Create bot**.
3. Check the bot's limits under **Risk limits**. It has its own set.
4. Choose **Start**. The first check follows within about 10 seconds.
5. Follow the **Activity** list.

![Bots page with a list of bots, the selected bot's results, its buttons and an activity list](../../assets/screenshots/trading/bots.jpg)

*A running bot. Captured from version 0.4 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Start | Begins with the newest closed bar. If the signal is already to hold, the bot buys at once. |
| Pause and Resume | Stops decisions for now. Any position stays open. |
| Stop | Ends the run. Any position stays open, and you can sell it in Paper trading. |
| Change settings | Available when the bot is stopped and holds nothing. |
| Copy | Creates another bot from the same settings. |

## What to expect

The bot decides once per closed bar, about a minute after the bar closes. It buys with the share of cash you set, kept within its risk limits, and sells everything when the signal ends. Results will differ from a backtest because real prices, timing and costs differ.

## Common errors

| Message | Meaning |
| --- | --- |
| A running bot controls this account | Pause or stop the bot before you trade on its account yourself. |
| Order refused by the risk engine | The reasons follow the message. The bot decides again on the next bar. |
| Paused because its AI model is no longer approved | Someone retired the model. Stop the bot, sell its position and choose another strategy. |
| Will retry | Prices could not be read. The bot tries again every 10 seconds. |
| Not responding | The server has not run the bot for over 90 seconds. |

## Troubleshooting

If a bot does nothing, read the line under its name. Often the signal is simply to stay out. After the kill switch has been used, the bot stays paused until someone resumes it.

## Security and privacy

A bot has the rights of the person who started it and pauses if they lose the right to trade. It cannot skip the risk engine. Starting, pausing and every order are written to the audit log.

## Questions

**Can a bot lose money?** Yes, simulated money. Trading rules often lose, especially after fees.

**Does it run while my computer is off?** Only if the server runs somewhere else. On your own computer, the bot stops when the server stops and continues from the newest bar afterwards.

**How many bots can I have?** Up to 20 per organization.

## Related guides

- [Strategies](strategies.md)
- [AI models](ai-models.md)
- [Risk limits](risk-limits.md)
- [Paper trading](paper-trading.md)
