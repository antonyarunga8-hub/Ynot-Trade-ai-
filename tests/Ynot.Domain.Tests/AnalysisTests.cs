using Ynot.Domain;

public class IndicatorTests
{
    // Reference values were computed separately with exact fractions in Python, not with this code.
    static readonly decimal[] Closes = [44.34m, 44.09m, 44.15m, 43.61m, 44.33m, 44.83m, 45.10m, 45.42m, 45.84m, 46.08m, 45.89m, 46.03m, 45.61m, 46.28m, 46.28m, 46.00m, 46.03m, 46.41m, 46.22m, 45.64m];

    [Fact] public void Rsi_matches_reference() =>
        Assert.Equal([70.464135m, 66.249619m, 66.480942m, 69.346853m, 66.294713m, 57.915021m], Indicators.Rsi(Closes, 14).Skip(14).Select(v => Math.Round(v!.Value, 6)));
    [Fact] public void Ema_matches_reference() =>
        Assert.Equal([46.151121m, 46.17408m, 45.996054m], Indicators.Ema(Closes, 5).TakeLast(3).Select(v => Math.Round(v!.Value, 6)));
    [Fact] public void Sma_has_no_value_before_enough_history() => Assert.Equal([null, null, 2m, 3m, 4m], Indicators.Sma([1, 2, 3, 4, 5], 3));
    [Fact] public void Rsi_extremes()
    {
        Assert.Equal(100m, Indicators.Rsi([1, 2, 3, 4], 3)[3]);
        Assert.Equal(0m, Indicators.Rsi([4, 3, 2, 1], 3)[3]);
        Assert.Equal(50m, Indicators.Rsi([2, 2, 2, 2], 3)[3]);
    }
    [Fact] public void Atr_includes_gaps()
    {
        Candle C(int i, decimal h, decimal l, decimal c) => new(DateTimeOffset.UnixEpoch.AddHours(i), l, h, l, c, 1);
        // True ranges: 2, then a gap of 15 - 9 = 6, then 1. Seed (2+6)/2 = 4, then (4*1+1)/2 = 2.5.
        Assert.Equal([null, null, 4m, 2.5m], Indicators.Atr([C(0, 10, 8, 9), C(1, 10, 8, 9), C(2, 15, 13, 14), C(3, 14.5m, 13.5m, 14)], 2));
    }
}

public class BacktestTests
{
    static readonly BacktestSettings Free = new(1_000m, 0, 0, 0, 100, 30, TimeSpan.FromHours(1));

    /// <summary>Synthetic prices, used only to test the arithmetic.</summary>
    static List<Candle> Wave(int n, int seed = 7)
    {
        var random = new Random(seed);
        decimal price = 100;
        return Enumerable.Range(0, n).Select(i =>
        {
            var open = price;
            price = Math.Round(price * (1 + (decimal)(Math.Sin(i / 9.0) * 0.01 + (random.NextDouble() - 0.5) * 0.01)), 4);
            return new Candle(DateTimeOffset.UnixEpoch.AddHours(i), open, Math.Max(open, price), Math.Min(open, price), price, 1);
        }).ToList();
    }

    [Theory, InlineData(StrategyKind.SmaCross), InlineData(StrategyKind.RsiReversion)]
    public void Signals_never_depend_on_future_bars(StrategyKind kind)
    {
        var spec = new StrategySpec(kind, 5, 15);
        var all = Wave(200);
        var full = spec.Signals(all);
        for (var n = 20; n < 200; n += 13) Assert.Equal(full.Take(n), spec.Signals(all.Take(n).ToList()));
    }

    [Fact] public void Trades_fill_at_the_open_after_the_signal()
    {
        var spec = new StrategySpec(StrategyKind.SmaCross, 5, 15);
        var candles = Wave(300);
        var signals = spec.Signals(candles);
        var byTime = candles.Select((c, i) => (c, i)).ToDictionary(x => x.c.OpenTime, x => x.i);
        var result = Backtester.Run(candles, spec, Free);
        var trades = result.InSample.Trades.Concat(result.OutOfSample.Trades).ToList();
        Assert.True(trades.Count > 3);
        foreach (var t in trades)
        {
            var i = byTime[t.EntryTime];
            Assert.True(signals[i - 1]);
            Assert.Equal(candles[i].Open, t.EntryPrice);
            if (!t.ClosedAtEndOfTest) Assert.Equal(candles[byTime[t.ExitTime]].Open, t.ExitPrice);
        }
    }

    [Fact] public void Changing_out_of_sample_prices_leaves_in_sample_results_alone()
    {
        var spec = new StrategySpec(StrategyKind.SmaCross, 5, 15);
        var a = Wave(300);
        var cut = a.FindIndex(c => c.OpenTime == Backtester.Run(a, spec, Free).OutOfSample.From);
        var b = a.Select((c, i) => i < cut ? c : c with { Open = c.Open * 2, High = c.High * 2, Low = c.Low * 2, Close = c.Close * 2 }).ToList();
        Assert.Equal(Backtester.Run(a, spec, Free).InSample.Metrics, Backtester.Run(b, spec, Free).InSample.Metrics);
    }

    [Fact] public void Profit_equals_the_sum_of_trades_and_costs_reduce_it()
    {
        var spec = new StrategySpec(StrategyKind.SmaCross, 5, 15);
        var candles = Wave(300);
        var free = Backtester.Run(candles, spec, Free).InSample;
        var costly = Backtester.Run(candles, spec, Free with { FeeRate = 0.006m, HalfSpreadRate = 0.0001m, SlippageRate = 0.0002m }).InSample;
        foreach (var s in new[] { free, costly }) Assert.Equal(s.Metrics.NetProfit, s.Trades.Sum(t => t.Pnl), 10);
        Assert.Equal(costly.Metrics.TotalFees, costly.Trades.Sum(t => t.Fees), 10);
        Assert.Equal(0, free.Metrics.TotalFees);
        Assert.True(costly.Metrics.NetProfit < free.Metrics.NetProfit);
    }

    [Fact] public void Fees_match_a_hand_calculation()
    {
        // The price never moves after entry, so a 1% fee each way on 1,000 loses exactly 1000 - 1000/1.01*0.99.
        var candles = Enumerable.Range(0, 120).Select(i => { var p = i < 20 ? 100m + i : 120m; return new Candle(DateTimeOffset.UnixEpoch.AddHours(i), p, p, p, p, 1); }).ToList();
        var r = Backtester.Run(candles, new(StrategyKind.RsiReversion, RsiPeriod: 2, RsiBuyBelow: 98, RsiSellAbove: 99), Free with { FeeRate = 0.01m });
        Assert.Equal(0, r.InSample.Metrics.Trades); // RSI stays at 100 when nothing falls, so there is no entry
        var s = Backtester.Run(candles, new(StrategyKind.SmaCross, 2, 3), Free with { FeeRate = 0.01m, OutOfSamplePct = 50 }).InSample;
        var trade = Assert.Single(s.Trades);
        var qty = 1000m / (trade.EntryPrice * 1.01m);
        Assert.Equal(qty * trade.ExitPrice * 0.99m - 1000m, s.Metrics.NetProfit, 10);
    }

    [Fact] public void Bad_input_is_refused()
    {
        var c = Wave(200);
        (c[50], c[51]) = (c[51], c[50]);
        Assert.Throws<ArgumentException>(() => Backtester.Run(c, new(StrategyKind.SmaCross, 5, 15), Free));
        Assert.Throws<ArgumentException>(() => Backtester.Run(Wave(40), new(StrategyKind.SmaCross, 5, 15), Free));
        Assert.NotEmpty(new StrategySpec(StrategyKind.SmaCross, 50, 20).Validate());
    }
}
