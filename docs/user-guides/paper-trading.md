# Paper trading

Practise placing orders with simulated money against real prices.

*Applies to version 0.7. Last reviewed 2 January 2027.*

## Who this is for

Traders, administrators and owners can place orders. Other roles can look.

## Before you start

Create a paper account with between 100 and 1,000,000 simulated dollars.

## Steps

1. Open **Paper trading** and choose **Buy** or **Sell**.
2. Choose the market and the order type.
3. Enter a quantity. For a limit or stop order, enter your price too.
4. Check the estimated value and fee, then place the order.
5. Read the result. A refused order lists every limit it broke.

To protect a position, choose **Add a stop** beside it, enter a stop price below the current bid, and place the order.

![Paper trading page with account figures, an order form, one position and a list of orders](../../assets/screenshots/trading/paper-trading.jpg)

*A filled order, an order waiting for its price, and an order refused by the risk engine. Captured from version 0.7 running with live Coinbase Exchange prices and a test account.*

![A stop order waiting below the current price, shown beside the position it protects](../../assets/screenshots/trading/stop-order.jpg)

## Controls

| Control | What it does |
| --- | --- |
| Market order | Fills at once at the current price. |
| Limit order | Waits until the market reaches your price or better. The server watches it, so you can close the browser. |
| Stop order | Sells for you when the bid falls to your stop price. Only for positions you hold. |
| Cancel | Removes an order that is still open. |
| Account value | Cash plus positions at the current bid price. |

## What to expect

Buys fill at the ask price plus 0.02% slippage and sells at the bid less 0.02%, each with a 0.60% fee. These are assumptions, not a broker's prices. Orders always fill completely, which a large real order might not.

### How stop orders work

- The server compares the bid with your stop price about every 5 seconds. Your browser can be closed. A very short dip between two checks can be missed.
- When the bid is at or below the stop, the order sells at that bid, less slippage and the fee. If the price jumped, this can be far below your stop.
- The stop never acts on an old or missing price. It waits until a fresh one arrives.
- It still sells after a loss limit has stopped you from buying.
- It sets aside the quantity it will sell. To sell that part yourself, cancel the stop first.
- You get an [alert](alerts.md) when a stop sells, or if it could not sell and was cancelled.
- The kill switch cancels stops too, and your position stays open without one.

## Common errors

| Message | Meaning |
| --- | --- |
| The latest price is … seconds old | The price is older than your limit allows. Try again shortly. |
| Not enough available cash | Cash must cover the order, its fee and your open buy orders. |
| You cannot sell more than you hold | Short selling is not supported. |
| Open sell or stop orders already cover part of this position | Cancel one of them, then sell. |
| The stop price must be below the current bid | At or above the bid, it would sell at once. Use a market order for that. |
| Stop orders are not available in a bot's account | The bot decides when to sell. Pause it if you want to sell yourself. |
| A running bot controls this account | Pause or stop the bot before you trade here. |
| The emergency kill switch is on | See the risk limits guide. |

## Troubleshooting

If account value shows **Unknown**, a position has no fresh price. Buying stays blocked until prices return.

## Security and privacy

Each organization sees only its own accounts. Every order is written to the audit log, including refused ones.

## Questions

**What if I click twice?** Each order has its own ID, so sending it again does not trade twice.

**Does a stop limit my loss to a fixed amount?** No. It starts the sale at your price, but the sale happens at the market price. It also cannot act while the server is off.

**Is leverage available?** No. You can spend only the cash in the account.

## Related guides

- [Risk limits](risk-limits.md)
- [Markets](markets.md)
- [Backtests](backtests.md)
- [Bots](bots.md)
