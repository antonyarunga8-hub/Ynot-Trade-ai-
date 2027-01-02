# Paper trading

Practise placing orders with simulated money against real prices.

*Applies to version 0.4. Last reviewed 2 January 2027.*

## Who this is for

Traders, administrators and owners can place orders. Other roles can look.

## Before you start

Create a paper account with between 100 and 1,000,000 simulated dollars.

## Steps

1. Open **Paper trading** and choose **Buy** or **Sell**.
2. Choose the market and the order type.
3. Enter a quantity. For a limit order, enter your price too.
4. Check the estimated value and fee, then place the order.
5. Read the result. A refused order lists every limit it broke.

![Paper trading page with account figures, an order form, one position and a list of orders](../../assets/screenshots/trading/paper-trading.jpg)

*A filled order, an order waiting for its price, and an order refused by the risk engine. Captured from version 0.4 running with live Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Market order | Fills at once at the current price. |
| Limit order | Waits until the market reaches your price or better. The server watches it, so you can close the browser. |
| Cancel | Removes an order that is still open. |
| Account value | Cash plus positions at the current bid price. |

## What to expect

Buys fill at the ask price plus 0.02% slippage and sells at the bid less 0.02%, each with a 0.60% fee. These are assumptions, not a broker's prices. Orders always fill completely, which a large real order might not.

## Common errors

| Message | Meaning |
| --- | --- |
| The latest price is … seconds old | The price is older than your limit allows. Try again shortly. |
| Not enough available cash | Cash must cover the order, its fee and your open buy orders. |
| You cannot sell more than you hold | Short selling is not supported. |
| A running bot controls this account | Pause or stop the bot before you trade here. |
| The emergency kill switch is on | See the risk limits guide. |

## Troubleshooting

If account value shows **Unknown**, a position has no fresh price. Buying stays blocked until prices return.

## Security and privacy

Each organization sees only its own accounts. Every order is written to the audit log, including refused ones.

## Questions

**What if I click twice?** Each order has its own ID, so sending it again does not trade twice.

**Is leverage available?** No. You can spend only the cash in the account.

## Related guides

- [Risk limits](risk-limits.md)
- [Markets](markets.md)
- [Backtests](backtests.md)
- [Bots](bots.md)
