# Backtests

Replay a simple trading rule over past prices, with costs, to see how it would have done.

*Applies to version 0.7. Last reviewed 2 January 2027.*

## Who this is for

Analysts, traders, administrators and owners can run tests. Viewers can read saved runs.

## Before you start

Know what a moving average or RSI measures. The markets guide has short explanations.

## Steps

1. Choose a market, timeframe and amount of history.
2. Choose a strategy and its settings.
3. Set the costs to match what you would really pay.
4. Choose **Run backtest**. The first run on new history takes longer because prices are downloaded.
5. Compare the out-of-sample column with the in-sample column and with buy and hold.

![Backtest page with settings, an account value chart and a table comparing in-sample with out-of-sample measures](../../assets/screenshots/ai-research/backtests.jpg)

*A finished run. Captured from version 0.7 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| In-sample | The first 70% of the bars, where you try out settings. |
| Out-of-sample | The last 30%. It starts again with the same cash and no position. |
| Half spread and slippage | Added to every buy price and taken from every sell price. |
| Data fingerprint | Identifies the exact prices used. The same fingerprint and settings give the same result. |

## What to expect

A signal at the close of one bar trades at the open of the next, so a test never uses a price it could not have known. A position still open at the end is closed at the last price, with costs.

## Common errors

| Message | Meaning |
| --- | --- |
| The fast average must be shorter than the slow average | Swap or change the two lengths. |
| Not enough history | Choose more bars or shorter settings. |
| Coinbase Exchange did not return usable data | Prices could not be downloaded, so no test was run. |

## Troubleshooting

If out-of-sample results are much worse than in-sample results, the settings probably fit the past too closely. If you retry many settings against the same out-of-sample period, it stops being a fair check.

## Security and privacy

Runs are visible to everyone in your organization and to nobody outside it. You cannot run your own code here.

## Questions

**Does a good result mean I will make money?** No. Markets change, and a few lucky trades can make a weak rule look good.

**Which markets are covered?** Only markets that still trade today. That flatters results compared with testing everything that once traded.

## Related guides

- [Markets](markets.md)
- [Strategies](strategies.md)
- [Risk limits](risk-limits.md)
