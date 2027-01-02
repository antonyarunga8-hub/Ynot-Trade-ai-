# Markets

See current prices and price history for BTC, ETH and SOL in US dollars.

*Applies to version 0.4. Last reviewed 2 January 2027.*

## Who this is for

Anyone researching a market. Every role can use it.

## Before you start

You need to be signed in.

## Steps

1. Open **Markets** and choose a market at the top right.
2. Check the line under the price. It shows the source and how old the price is.
3. Choose a timeframe from 5 minutes to 1 day.
4. Scroll or pinch on the chart to zoom, and drag to move through time.

![Markets page with the BTC-USD price, bid, ask, two indicators and a candlestick chart](../../assets/screenshots/market-research/markets.jpg)

*Markets, showing one-hour bars. Captured from version 0.4 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Bid and ask | The best price to sell at and to buy at now. |
| RSI (14) | Compares recent rises with falls on a scale from 0 to 100. |
| ATR (14) | The average size of a bar's price range, in dollars. |
| 20-bar and 50-bar average | The average closing price over that many bars. |

## What to expect

The price refreshes every 3 seconds. Bars appear about a minute after they close. Indicators use closed bars only.

## Common errors

| Message | Meaning |
| --- | --- |
| Coinbase Exchange did not return usable data | The provider could not be reached. No other number is shown in its place. |
| Stale | The last trade is more than 30 seconds old. |

## Troubleshooting

If prices do not load, check the provider state in the yellow bar. If it says unavailable, wait and choose **Try again**.

## Security and privacy

The server requests prices, so the provider does not see who you are. Check the provider's market data terms before you show these prices to paying customers.

## Questions

**Why are some bars missing?** The provider sends no bar when nothing traded. The app reports the gap and does not fill it.

**Do the indicators predict the price?** No. They summarize past prices.

## Related guides

- [Backtests](backtests.md)
- [Paper trading](paper-trading.md)
