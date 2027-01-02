# Losses and drawdown

*Level 4 topics. About 7 minutes. Version 1. Last checked 2 January 2027.*

After this lesson you can work out the gain needed to recover from a loss, measure a drawdown and explain what loss limits can and cannot do.

## Losses need bigger gains

After a loss you have less money to earn it back with. The gain you need is always larger than the loss.

> Gain needed = loss ÷ (1 − loss)

| Loss | Gain needed to recover |
| --- | --- |
| 10% | 11.1% |
| 20% | 25% |
| 50% | 100% |
| 80% | 400% |

Small losses are easy to recover from. Large ones may never be. That is why traders limit losses first and look for gains second.

## Drawdown

A **drawdown** is the fall from an account's highest value to its value now.

> Drawdown = (peak − current value) ÷ peak × 100

**Example:** an account grows from 10,000 to 12,500 and then falls to 10,000. The drawdown is 2,500 ÷ 12,500 = 20%, although the account is back where it started.

The **largest drawdown** shows the worst fall so far. It is not the worst that can happen.

## Losing streaks

Losing several times in a row is normal, even for a method that works. What matters is how much each loss takes.

> Value left = start × (1 − loss per trade) ^ number of losses

**Example:** ten losses in a row leave 90.4% of an account when each takes 1%. They leave only 34.9% when each takes 10%.

## What loss limits do here

Every paper account has a daily loss limit and a drawdown limit. When one is reached, the risk engine refuses new buy orders. Sell orders still work, so you are never trapped in a position.

The limits **do not sell for you**. A position you already hold can keep losing. The limits also cannot stop a sudden jump in price.

You can change them under [Risk limits](../user-guides/risk-limits.md) if your role allows it. Raising a limit in the middle of a loss defeats its purpose.

## Sources

- The formulas are arithmetic, and you can check each example yourself.
- The behaviour of the limits is described in the [Risk limits guide](../user-guides/risk-limits.md).
