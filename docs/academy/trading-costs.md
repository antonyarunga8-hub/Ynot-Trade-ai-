# What a trade really costs

*Level 1 topics. About 8 minutes. Version 1. Last checked 2 January 2027.*

After this lesson you can work out the spread, the fees and how far a price must rise before a trade breaks even.

## Bid, ask and spread

A market has two prices at any moment:

- The **ask** is the lowest price a seller accepts now. You pay it when you buy.
- The **bid** is the highest price a buyer offers now. You get it when you sell.

The gap between them is the **spread**. If you buy and sell at once, you lose the spread even though the market did not move.

> Spread in percent = (ask − bid) ÷ ask × 100

**Example:** the bid is 99.80 and the ask is 100.00. The spread is 0.20, or 0.2%.

## Fees on both sides

Most venues charge a fee on each order, as a share of its value. A complete trade has two orders, a buy and a sell, so you pay twice.

**Example:** the fee is 0.6%. You buy for 1,000 and pay 6.00. You sell for 1,000 and pay another 6.00. The trade cost 12.00, and the price never moved.

Paper trading here assumes a 0.6% fee on each order. It is an assumption, not a quote from a broker. Real fees differ between venues and customers.

## Slippage

**Slippage** is the difference between the price you expected and the price you got. Prices move while an order travels, and a large order can use up the best offers.

Paper trading here adds 0.02% slippage to each market order, always against you. Real slippage varies, and it is often worst when prices move fast.

A **limit order** sets the worst price you accept. It protects the price, but it may never fill.

## Break-even

A trade breaks even when the sale, after its fee, returns everything the purchase cost. With the same fee on both sides:

> Rise needed = (1 + fee) ÷ (1 − fee) − 1

**Example:** the fee is 0.6%, or 0.006. The price must rise by 1.006 ÷ 0.994 − 1 = 1.207%. Spread and slippage come on top.

## Why frequent trading is expensive

Costs repeat with every trade. Ten complete trades at a 0.6% fee per order cost about 12% of the amount traded each time, whether the trades win or lose.

A method that trades often must therefore gain more per trade just to stay level. This is why [backtests](../user-guides/backtests.md) here always include costs.

## Sources

- [Order Types](https://www.finra.org/investors/investing/investment-products/stocks/order-types), FINRA, on market, limit and stop orders
- The fee and slippage figures are the ones this app uses. You can see them under the order form in [Paper trading](../user-guides/paper-trading.md).
