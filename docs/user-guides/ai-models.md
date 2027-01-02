# AI models

Train a model to estimate whether the price will rise, and see whether it holds up on prices it has never seen.

*Applies to version 0.4. Last reviewed 2 January 2027.*

## Who this is for

Analysts, traders, administrators and owners can train models. Viewers can read the results.

## Before you start

Read the backtests guide first. Expect most models to fail. Short-term prices are very hard to predict, and trading costs remove small advantages.

## Steps

1. Open **AI models** and choose a market, model type, timeframe, forecast and history.
2. Choose **Train and test**. This can take a few minutes, and you can leave the page.
3. Read the result under **Checks**. A model must pass all six.
4. If it is approved, choose **Save as strategy**, then create a bot that uses it on the same market and timeframe.

![AI models page showing a trained model's verdict, its checks and the training form](../../assets/screenshots/ai-research/ai-models.jpg)

*A model trained and judged on real prices. Captured from version 0.4 running with Coinbase Exchange prices and a test account.*

## Controls

| Control | What it does |
| --- | --- |
| Logistic regression | Weighs ten measures of recent price and volume. The simpler type. |
| Boosted trees | Combines 100 small decision trees. It can find more complex patterns, and false ones. |
| Forecast | How far ahead the model looks: the next 1, 6 or 24 bars. |
| History | How many past bars to use. The second half is used only for testing. |
| Save as strategy | Lets bots follow an approved model. |
| Retire model | Stops bots from using it. This cannot be undone. |

## What to expect

The test has five periods. For each one, a new model learns only from outcomes known before the period began. Its forecasts are then traded with costs. It buys when the chance of a rise is at least 55% and sells when it falls below 50%.

| Check | What it asks |
| --- | --- |
| Forecasts better than guessing | Is the improvement too large to be luck? |
| Makes money after costs | Is the return above zero? |
| Beats buy and hold | Was trading better than simply holding? |
| Beats the simple rules | Was it better than moving averages and RSI? |
| Works in most periods | Did it gain in at least three of five periods? |
| Enough trades to judge | Were there at least 10 trades? |

If you train many models, one will look good by luck. Each scored attempt therefore makes the first check stricter for the next one.

An approved model is trained once more on the whole history before a bot uses it. That final version has no test score of its own, so watch how its bot does on new prices.

## Common errors

| Message | Meaning |
| --- | --- |
| The model trainer is not responding | The training program is not running. See the project README. |
| Your organization is already training a model | Wait for it to finish. Only one runs at a time. |
| Bars are missing at the provider | The market has gaps or is too new. Choose a shorter history. |
| Training was interrupted by a restart | Train the model again. |
| A model works only on the market and timeframe it was trained on | Choose the same ones for the bot. |

## Troubleshooting

If a model is right more than half the time but loses money, look at its trades and fees. Each purchase and sale together cost about 1.3% here, so frequent trading needs large, reliable moves.

## Security and privacy

Models see only public prices. They cannot place orders. A bot using a model goes through the same risk engine as everyone else, and it pauses if the model is retired. Results cannot be edited afterwards, and failed attempts stay in the history.

## Questions

**Does approval mean it will make money?** No. It means the model did well on past prices under strict rules. Use it only with simulated money.

**Does the model keep learning?** No. It stays as it was trained. Train a new one to use newer prices.

**Is this like ChatGPT?** No. These are small statistical models that only read price and volume numbers.

## Related guides

- [Backtests](backtests.md)
- [Strategies](strategies.md)
- [Bots](bots.md)
