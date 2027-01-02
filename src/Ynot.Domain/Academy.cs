namespace Ynot.Domain;

/// <summary>With options, the answer is the index of the right one. Without, it is a number within the tolerance.</summary>
public sealed record Question(string Text, string Section, string Explanation, IReadOnlyList<string>? Options, decimal Answer, decimal Tolerance = 0, string? Unit = null)
{
    public bool IsRight(decimal answer) => Math.Abs(answer - Answer) <= Tolerance;
}

/// <summary>Questions for the Academy lessons. The lesson texts are in docs/academy. Each attempt gets its own numbers and order.</summary>
public static class Academy
{
    /// <summary>Course order. Each check opens after the one before it is passed.</summary>
    public static readonly string[] Lessons = ["before-you-trade", "trading-costs", "losses-and-drawdown", "position-sizing"];
    public const int QuestionsPerCheck = 5, PassMark = 4;

    public static IReadOnlyList<Question> Questions(string lesson, int seed)
    {
        var r = new Random(seed);
        decimal Pick(params decimal[] of) => of[r.Next(of.Length)];
        // The right option is written first and then shuffled.
        Question Choice(string section, string text, string why, params string[] options)
        {
            var right = options[0];
            r.Shuffle(options);
            return new(text, section, why, options, Array.IndexOf(options, right));
        }
        Question Number(string section, string text, decimal answer, string unit, FormattableString why, decimal tolerance = 0.01m) =>
            new(text, section, FormattableString.Invariant(why), null, answer, tolerance, unit);
        static string T(FormattableString s) => FormattableString.Invariant(s);

        var list = new List<Question>();
        switch (lesson)
        {
            case "before-you-trade":
                list.Add(Choice("What paper trading proves", "You made a profit on paper for a month. What does that show?",
                    "Paper trading shows how orders and costs work and can reveal that an idea fails. A short run of profit can be luck, and real markets add effects that paper trading leaves out.",
                    "The idea has not failed yet, but it may still lose real money", "The idea will make money with real funds", "You are ready to trade with borrowed money", "The market has become safer"));
                list.Add(Choice("What paper trading proves", "Which effect does paper trading here leave out?",
                    "Every order that fills here fills in full. A large real order can use up the best prices and move the market. Fees and real prices are included.",
                    "A large order moving the price against you", "Fees", "Real market prices", "The difference between bid and ask"));
                list.Add(Choice("Investing, trading and speculation", "What best describes speculation?",
                    "Speculation accepts a high chance of loss for the chance of a large gain. Most short-term crypto trading fits that description.",
                    "Accepting a high chance of loss for the chance of a large gain", "Holding something for years for its income", "Buying only when a profit is certain", "Trading with simulated money"));
                list.Add(Choice("Money you can afford to lose", "Which money could be used for trading?",
                    "You can lose all of it, so only money you do not need is suitable. Bills, emergency savings and loans are not.",
                    "Spare money you could lose completely without hardship", "Next month's rent, if you plan to sell before it is due", "Emergency savings", "A loan with a low interest rate"));
                list.Add(Choice("Money you can afford to lose", "True or false: to finish these lessons you must eventually trade real money.",
                    "False. Everything here uses simulated money, and not trading is always a valid choice.", "False", "True"));
                list.Add(Choice("Spot a scam", "Someone you met online offers a trading service with a guaranteed 5% profit each month. What does the guarantee tell you?",
                    "Nobody can guarantee a trading profit. The promise itself is a sign of a scam.",
                    "It is a sign of a scam", "The service is registered", "The risk is low but not zero", "The profit is small enough to be realistic"));
                list.Add(Choice("Spot a scam", "A person who says they work in support asks for the one-time code you just received. What do you do?",
                    "Never share a one-time code, password or recovery phrase. Real support staff do not need them.",
                    "Share nothing and contact the company through its own website", "Send the code if they know your name", "Send only half of the code", "Send it, then change your password"));
                var drawn = list.ToArray();
                r.Shuffle(drawn);
                return drawn[..QuestionsPerCheck];

            case "trading-costs":
            {
                decimal ask = Pick(50, 80, 200, 400), pct = Pick(0.1m, 0.25m, 0.5m, 1), bid = ask * (1 - pct / 100);
                list.Add(Number("Bid, ask and spread", T($"The bid is {bid:0.00##} and the ask is {ask:0.00}. What is the spread in percent of the ask?"), pct, "%",
                    $"({ask:0.00} − {bid:0.00##}) ÷ {ask:0.00} × 100 = {pct:0.##}%."));
                decimal value = Pick(500, 1_500, 2_000, 4_000), fee = Pick(0.2m, 0.4m, 0.5m), total = 2 * value * fee / 100;
                list.Add(Number("Fees on both sides", T($"The fee is {fee:0.##}% per order. You buy for {value:N0} and later sell for {value:N0}. How much do you pay in fees in total?"), total, "USD",
                    $"Each order costs {value:N0} × {fee:0.##}% = {total / 2:0.00}. Two orders cost {total:0.00}."));
                decimal f = Pick(0.1m, 0.25m, 0.3m, 0.8m, 1) / 100, rise = ((1 + f) / (1 - f) - 1) * 100;
                list.Add(Number("Break-even", T($"The fee is {f * 100:0.##}% per order. Ignoring spread and slippage, by what percentage must the price rise before you break even? Round to two decimals."), rise, "%",
                    $"{1 + f:0.####} ÷ {1 - f:0.####} − 1 = {rise:0.000}%."));
                list.Add(Choice("Bid, ask and spread", "You buy with a market order. Which price do you start from?",
                    "A buyer pays the ask, the lowest price a seller accepts. Slippage can make the final price slightly worse.",
                    "The ask", "The bid", "The middle of bid and ask", "The last traded price"));
                list.Add(Choice("Slippage", "What does a limit order protect you from, and what does it risk?",
                    "A limit order never fills at a worse price than you set, but it may never fill at all.",
                    "It protects the price, but may never fill", "It always fills, but at any price", "It avoids fees, but fills later", "It removes the spread, but costs more"));
                return list;
            }
            case "losses-and-drawdown":
            {
                decimal loss = Pick(15, 25, 30, 40, 60), gain = loss / (100 - loss) * 100;
                list.Add(Number("Losses need bigger gains", T($"An account loses {loss:0}%. What gain in percent brings it back to where it was? Round to one decimal."), gain, "%",
                    $"{loss / 100:0.##} ÷ (1 − {loss / 100:0.##}) = {gain:0.00}%.", 0.1m));
                decimal peak = Pick(8_000, 12_000, 16_000, 20_000), down = Pick(5, 15, 25, 35), now = peak * (1 - down / 100);
                list.Add(Number("Drawdown", T($"An account started at 5,000, reached a peak of {peak:N0} and is now at {now:N0}. What is its drawdown in percent?"), down, "%",
                    $"({peak:N0} − {now:N0}) ÷ {peak:N0} × 100 = {down:0}%. The starting value does not matter.", 0.1m));
                decimal each = Pick(2, 5, 10), left = 10_000;
                var times = r.Next(3, 6);
                for (var i = 0; i < times; i++) left *= 1 - each / 100;
                list.Add(Number("Losing streaks", T($"An account of 10,000 loses {each:0}% of its current value {times} times in a row. How much is left? Round to a whole number."), left, "USD",
                    $"10,000 × {1 - each / 100:0.##} ^ {times} = {left:N2}.", 1));
                list.Add(Choice("What loss limits do here", "A paper account reaches its daily loss limit while it holds Bitcoin. What happens?",
                    "The risk engine refuses new buy orders and still accepts sell orders. It does not sell the position, which can keep losing.",
                    "New buys are refused, and the Bitcoin is kept until you sell it", "The Bitcoin is sold automatically", "All orders are refused, including sells", "The lost money is returned"));
                list.Add(Choice("Losses need bigger gains", "Account A loses 50% and then gains 50%. Account B does not change. Which is worth more now?",
                    "A falls to half, and 50% of that half adds only a quarter. A ends at 75% of its starting value.",
                    "Account B", "Account A", "They are worth the same", "It depends on the starting value"));
                return list;
            }
            case "position-sizing":
            {
                decimal account = Pick(4_000, 8_000, 15_000, 20_000), risk = Pick(0.5m, 1, 2), amount = account * risk / 100;
                list.Add(Number("Decide the loss first", T($"Your account is worth {account:N0} and you risk {risk:0.##}% per trade. How much may one trade lose?"), amount, "USD",
                    $"{account:N0} × {risk:0.##}% = {amount:0.00}."));
                decimal entry = Pick(40, 100, 250), distance = Pick(2, 4, 5, 8), atRisk = Pick(60, 100, 200), quantity = atRisk / distance;
                list.Add(Number("Work out the size", T($"You may lose {atRisk:0}. You plan to buy at {entry:0.00} and sell at {entry - distance:0.00} if the idea is wrong. Ignoring costs, how many units do you buy?"), quantity, "units",
                    $"{atRisk:0} ÷ ({entry:0.00} − {entry - distance:0.00}) = {quantity:0.##} units."));
                decimal stop = Pick(4, 5, 8, 20), risked = Pick(40, 80, 120), position = risked / stop * 100;
                list.Add(Number("Work out the size", T($"You may lose {risked:0} and your stop is {stop:0}% below the entry price. Ignoring costs, what is the largest position value?"), position, "USD",
                    $"{risked:0} ÷ {stop:0}% = {position:N2}."));
                list.Add(Choice("Work out the size", "You keep the same amount at risk but move the stop further away. What happens to the position size?",
                    "Each unit can now lose more, so you must buy fewer units to keep the same loss.",
                    "It gets smaller", "It gets larger", "It stays the same", "It no longer matters"));
                list.Add(Choice("Several positions at once", "You hold Bitcoin, Ether and Solana and risk 1% on each. All three fall to their stops on the same day. About how much do you lose?",
                    "Related markets often fall together, so the risks add up to about 3%, plus costs.",
                    "About 3%, plus costs", "1%, because each trade is limited to 1%", "About 0.3%, because the risk is spread", "Nothing until you sell"));
                return list;
            }
            default: throw new ArgumentException($"There is no lesson named {lesson}.");
        }
    }
}

public sealed record RoundTrip(decimal AccountValue, Trade Buy, Trade Sell);
public sealed record PracticalCheck(string Name, bool Passed, string Detail);

/// <summary>Marks the practical exercise from trades the learner really made on paper.</summary>
public static class Practical
{
    public const decimal RiskPct = 1, StopPct = 10;
    const decimal Rounding = 0.02m; // the app shows two decimals, so sums of two rounded figures can be this far off

    /// <summary>The latest purchase made while the account held only cash and sold in full by the very next trade. Only cash means the account value is known exactly.</summary>
    public static RoundTrip? Latest(decimal startingCash, IReadOnlyList<(Trade Trade, bool Mine)> trades)
    {
        RoundTrip? found = null;
        var cash = startingCash;
        var held = new Dictionary<string, decimal>();
        for (var i = 0; i < trades.Count; i++)
        {
            var (t, mine) = trades[i];
            if (t.Side == Side.Buy && mine && held.Values.All(q => q == 0) && i + 1 < trades.Count
                && trades[i + 1] is (var next, true) && next.Side == Side.Sell && next.Symbol == t.Symbol && next.Quantity == t.Quantity)
                found = new(cash, t, next);
            var sign = t.Side == Side.Buy ? 1 : -1;
            held[t.Symbol] = held.GetValueOrDefault(t.Symbol) + sign * t.Quantity;
            cash -= sign * t.Quantity * t.Price + t.Fee;
        }
        return found;
    }

    public static IReadOnlyList<PracticalCheck> Mark(RoundTrip trip, decimal fees, decimal priceResult)
    {
        var size = trip.Buy.Quantity * trip.Buy.Price / trip.AccountValue * 100;
        var target = RiskPct / StopPct * 100;
        return
        [
            // Slightly above the target is allowed, because the price can move between planning and buying.
            new("Position size", size >= target * 0.9m && size <= target * 1.02m, FormattableString.Invariant(
                $"Your purchase was {size:0.00}% of the account. Risking {RiskPct}% with a stop {StopPct}% below allows up to {target:0}%, and this exercise accepts {target * 0.9m:0} to {target * 1.02m:0.0}%.")),
            new("Fees", Math.Abs(fees - (trip.Buy.Fee + trip.Sell.Fee)) <= Rounding, "Add the fee of the buy order and the fee of the sell order."),
            new("Result from the price alone", Math.Abs(priceResult - (trip.Sell.Price - trip.Buy.Price) * trip.Buy.Quantity) <= Rounding, "Take the sell price minus the buy price, times the quantity. Leave fees out. A loss is negative."),
        ];
    }
}
