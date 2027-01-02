using Ynot.Domain;

public class AccountHistoryTests
{
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static DateTimeOffset At(double minutes) => T0.AddMinutes(minutes);
    static AccountHistory Build(Trade[] trades, params (int Minute, decimal Close)[] bars) => AccountHistory.Build(1000, T0, trades, Enumerable.Range(1, 5).Select(i => At(i * 5)),
        new Dictionary<string, IReadOnlyDictionary<DateTimeOffset, decimal>> { ["X"] = bars.ToDictionary(b => At(b.Minute), b => b.Close) });

    [Fact] public void Values_the_account_from_trades_and_closes()
    {
        // Buys 2 at 100 for a fee of 1, sells 2 at 120 for a fee of 2. Worked out by hand.
        var h = Build([new(At(18), "X", Side.Sell, 2, 120, 2), new(At(7), "X", Side.Buy, 2, 100, 1)], (5, 1), (10, 110), (15, 90), (20, 500), (25, 1));
        Assert.Equal([1000m, 1000, 1019, 979, 1037, 1037], h.Points.Select(p => p.Equity));
        Assert.Equal(0, h.Missing);
        Assert.Equal((1019m - 979) / 1019 * 100, h.MaxDrawdownPct);
    }

    [Fact] public void A_missing_price_leaves_a_gap_only_while_something_is_held()
    {
        var h = Build([new(At(7), "X", Side.Buy, 2, 100, 0), new(At(18), "X", Side.Sell, 2, 120, 0)], (10, 110));
        Assert.Equal(1, h.Missing); // minute 15. Minutes 5, 20 and 25 hold cash only and need no price.
        Assert.Equal([0, 5, 10, 20, 25], h.Points.Select(p => (p.Time - T0).TotalMinutes));
    }

    [Fact] public void A_trade_on_the_bar_close_counts_in_that_bar() =>
        Assert.Equal(1100, Build([new(At(10), "X", Side.Buy, 1, 100, 0)], (10, 200), (15, 200), (20, 200), (25, 200)).Points[2].Equity);

    [Fact] public void Nothing_before_the_account_existed_is_shown() =>
        Assert.Equal(T0, Assert.Single(AccountHistory.Build(5, T0, [], [At(-5), T0], new Dictionary<string, IReadOnlyDictionary<DateTimeOffset, decimal>>()).Points).Time);
}
