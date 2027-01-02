# Strategies

Save trading rules under a name and keep every version of them.

*Applies to version 0.7. Last reviewed 2 January 2027.*

## Who this is for

Analysts, traders, administrators and owners can save strategies. Viewers can read them.

## Before you start

Try your settings under **Backtests** first.

## Steps

1. Open **Strategies** and enter a name.
2. Choose the strategy type and its settings, then choose **Save strategy**.
3. To change the rules later, choose **Add a version**. The old version stays.

![Strategies page with a form and a saved strategy that has two versions](../../assets/screenshots/ai-research/strategies.jpg)

*A strategy with two versions. Captured from version 0.7 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Moving average cross | Holds while the average of the last few bars is above the average of more bars. |
| RSI reversion | Buys after a sharp fall and sells once the price has recovered. |
| Add a version | Saves new settings beside the old ones. |

## What to expect

Saved versions appear in the bot form, and under **Start from** in Backtests.

## Common errors

| Message | Meaning |
| --- | --- |
| A strategy with this name already exists | Choose another name, or add a version to the existing strategy. |
| The fast average must be shorter than the slow average | Swap or change the two lengths. |

## Troubleshooting

Saving a new version does not change any bot. To use it, stop the bot, sell its position and change its settings.

## Security and privacy

Strategies are visible to everyone in your organization and to nobody outside it. Strategies are settings only, so nobody can run their own code.

## Questions

**Can I delete a strategy?** Not yet. Versions are kept so that past results stay explainable.

## Related guides

- [Backtests](backtests.md)
- [AI models](ai-models.md)
- [Bots](bots.md)
