# Position sizing

*Level 4 topics. About 9 minutes. Version 2. Last checked 2 January 2027.*

After this lesson you can decide how much to buy from how much you are willing to lose.

## Decide the loss first

Many beginners ask how much they can gain. A safer first question is how much this trade may cost if it goes wrong.

A common rule of thumb is to risk no more than about 1% of the account on one trade. It is a convention, not a law or a promise. A smaller share is safer.

> Amount at risk = account value × risk per trade

**Example:** an account of 10,000 with 1% risk may lose 100 on one trade.

## Choose the exit before you buy

Your **stop price** is the price at which you accept that the idea was wrong and sell. Choose it before you buy, while you are calm.

The **stop distance** is the gap between the price you pay and the stop price. Put the stop where the idea is proven wrong, not where the loss feels comfortable.

A **stop order** can do the selling for you. In [Paper trading](../user-guides/paper-trading.md), choose **Add a stop** beside your position. When the bid falls to your stop price, the order sells at the market price.

## Work out the size

> Quantity = amount at risk ÷ (entry price − stop price)

**Example:** you may lose 100. You buy at 50.00 and your stop is 45.00, so each unit can lose 5.00. The quantity is 100 ÷ 5 = 20 units.

Those 20 units cost 1,000. You put 1,000 into the position, but plan to lose at most 100 of it. The position's value and the amount at risk are different things.

With the stop given in percent, there is a shortcut:

> Position value = amount at risk ÷ stop distance in percent

A wider stop means a smaller position, not a bigger loss.

## When the plan fails

The real loss can be larger than planned:

- Fees, spread and slippage come on top. For a tight stop they can cost as much as the move itself.
- Price can jump past your stop. A stop order then sells at the next price available, which can be much lower. It starts the sale but does not guarantee the price.
- Without a stop order you may not be there to sell. Crypto markets never close.

Leave room for this by risking less than the most you could accept.

## Several positions at once

Five positions that each risk 1% can lose 5% together. That happens when they move the same way, which is called **correlation**.

Investments of the same kind tend to move together. Bitcoin, Ether and Solana often fall on the same day, so treat them partly as one position and count the total at risk.

## Sources

- [Order Types](https://www.finra.org/investors/investing/investment-products/stocks/order-types), FINRA, on market, limit and stop orders
- [Concentrate on Concentration Risk](https://www.finra.org/investors/insights/concentration-risk), FINRA, on investments that move together
- The formulas are arithmetic, and you can check each example yourself.
