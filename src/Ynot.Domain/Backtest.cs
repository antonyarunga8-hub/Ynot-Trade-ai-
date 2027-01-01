namespace Ynot.Domain;

public enum StrategyKind { SmaCross, RsiReversion, Model }

/// <summary>A constrained strategy definition. Users choose parameters; no user code is executed.</summary>
public sealed record StrategySpec(StrategyKind Kind, int Fast = 20, int Slow = 50, int RsiPeriod = 14, decimal RsiBuyBelow = 30, decimal RsiSellAbove = 55, Guid? ModelId = null)
{
    public IReadOnlyList<string> Validate()
    {
        var e = new List<string>();
        if (Kind == StrategyKind.Model) { if (ModelId is null) e.Add("Choose a model."); }
        else if (Kind == StrategyKind.SmaCross)
        {
            if (Fast is < 2 or > 400 || Slow is < 3 or > 400) e.Add("Average lengths must be between 2 and 400 bars.");
            if (Fast >= Slow) e.Add("The fast average must be shorter than the slow average.");
        }
        else
        {
            if (RsiPeriod is < 2 or > 100) e.Add("RSI length must be between 2 and 100 bars.");
            if (RsiBuyBelow is <= 0 or >= 100 || RsiSellAbove is <= 0 or >= 100 || RsiBuyBelow >= RsiSellAbove)
                e.Add("RSI levels must be between 0 and 100, with the buy level below the sell level.");
        }
        return e;
    }

    public int WarmupBars => Kind switch { StrategyKind.SmaCross => Slow, StrategyKind.RsiReversion => RsiPeriod + 1, _ => Features.Warmup };

    /// <summary>Desired state after each bar closes: true is long, false is flat, null is no decision yet.</summary>
    public bool?[] Signals(IReadOnlyList<Candle> candles)
    {
        if (Kind == StrategyKind.Model) throw new NotSupportedException("A model decides through ModelArtifact.");
        var closes = candles.Select(c => c.Close).ToArray();
        var s = new bool?[closes.Length];
        if (Kind == StrategyKind.SmaCross)
        {
            var fast = Indicators.Sma(closes, Fast);
            var slow = Indicators.Sma(closes, Slow);
            for (var i = 0; i < s.Length; i++) if (slow[i] is not null) s[i] = fast[i] > slow[i];
            return s;
        }
        var rsi = Indicators.Rsi(closes, RsiPeriod);
        var isLong = false;
        for (var i = 0; i < s.Length; i++)
        {
            if (rsi[i] is not { } value) continue;
            if (value < RsiBuyBelow) isLong = true; else if (value > RsiSellAbove) isLong = false;
            s[i] = isLong;
        }
        return s;
    }
}

public sealed record BacktestSettings(
    decimal StartingCash, decimal FeeRate, decimal HalfSpreadRate, decimal SlippageRate,
    decimal AllocationPct, decimal OutOfSamplePct, TimeSpan BarLength);

public sealed record BacktestTrade(
    DateTimeOffset EntryTime, decimal EntryPrice, DateTimeOffset ExitTime, decimal ExitPrice,
    decimal Quantity, decimal Fees, decimal Pnl, bool ClosedAtEndOfTest);

public sealed record EquityPoint(DateTimeOffset Time, decimal Equity);

public sealed record Metrics(
    decimal TotalReturnPct, decimal NetProfit, decimal BuyAndHoldReturnPct, decimal MaxDrawdownPct,
    double? Sharpe, double? Sortino, int Trades, decimal? WinRatePct, decimal? ProfitFactor,
    decimal? Expectancy, decimal? AverageWin, decimal? AverageLoss, decimal ExposurePct, decimal TotalFees);

public sealed record Segment(DateTimeOffset From, DateTimeOffset To, int Bars, Metrics Metrics,
    IReadOnlyList<BacktestTrade> Trades, IReadOnlyList<EquityPoint> Equity);

public sealed record BacktestResult(Segment InSample, Segment OutOfSample);

/// <summary>
/// Long/flat simulator. A signal from the close of bar t trades at the open of bar t+1, never at a price already used to decide.
/// In-sample and out-of-sample parts run as separate accounts, each starting flat with the same cash.
/// </summary>
public static class Backtester
{
    public static BacktestResult Run(IReadOnlyList<Candle> candles, StrategySpec spec, BacktestSettings s)
    {
        for (var i = 1; i < candles.Count; i++)
            if (candles[i].OpenTime <= candles[i - 1].OpenTime)
                throw new ArgumentException("Candles must be in strict time order without duplicates.");
        var first = spec.WarmupBars;
        var split = first + (int)((candles.Count - first) * (1 - s.OutOfSamplePct / 100m));
        if (split - first < 20 || candles.Count - split < 20)
            throw new ArgumentException("Not enough history: each part of the test needs at least 20 bars after warm-up.");
        // Signals are causal, so the out-of-sample part may use earlier bars for warm-up.
        var signals = spec.Signals(candles);
        return new(Simulate(candles, signals, first, split, s), Simulate(candles, signals, split, candles.Count, s));
    }

    /// <summary>Trades ready-made signals from bar <paramref name="from"/>. The signal of the bar before decides each trade.</summary>
    public static Segment RunSignals(IReadOnlyList<Candle> candles, bool?[] signals, int from, int to, BacktestSettings s) => Simulate(candles, signals, from, to, s);

    static Segment Simulate(IReadOnlyList<Candle> c, bool?[] signals, int from, int to, BacktestSettings s)
    {
        decimal cash = s.StartingCash, qty = 0, entryPrice = 0, entryFee = 0, fees = 0;
        DateTimeOffset entryTime = default;
        var impact = s.HalfSpreadRate + s.SlippageRate;
        var trades = new List<BacktestTrade>();
        var equity = new List<EquityPoint>(to - from);
        var barsHeld = 0;

        void Close(DateTimeOffset time, decimal reference, bool atEnd)
        {
            var price = reference * (1 - impact);
            var fee = price * qty * s.FeeRate;
            cash += price * qty - fee;
            fees += fee;
            trades.Add(new(entryTime, entryPrice, time, price, qty, entryFee + fee, (price - entryPrice) * qty - entryFee - fee, atEnd));
            qty = 0;
        }

        for (var i = from; i < to; i++)
        {
            var want = signals[i - 1] ?? false;
            if (want && qty == 0)
            {
                entryPrice = c[i].Open * (1 + impact);
                entryTime = c[i].OpenTime;
                var spend = cash * s.AllocationPct / 100m;
                qty = spend / (entryPrice * (1 + s.FeeRate));
                entryFee = entryPrice * qty * s.FeeRate;
                cash -= entryPrice * qty + entryFee;
                fees += entryFee;
            }
            else if (!want && qty > 0) Close(c[i].OpenTime, c[i].Open, false);
            if (qty > 0) barsHeld++;
            if (i == to - 1 && qty > 0) Close(c[i].OpenTime + s.BarLength, c[i].Close, true);
            equity.Add(new(c[i].OpenTime + s.BarLength, cash + qty * c[i].Close));
        }
        var hold = (c[to - 1].Close / c[from].Open - 1) * 100;
        return new(c[from].OpenTime, c[to - 1].OpenTime + s.BarLength, to - from,
            Measure(s, equity, trades, fees, hold, barsHeld), trades, equity);
    }

    static Metrics Measure(BacktestSettings s, List<EquityPoint> equity, List<BacktestTrade> trades, decimal fees, decimal hold, int barsHeld)
    {
        decimal peak = s.StartingCash, maxDd = 0, prev = s.StartingCash;
        var returns = new double[equity.Count];
        for (var i = 0; i < equity.Count; i++)
        {
            var e = equity[i].Equity;
            peak = Math.Max(peak, e);
            maxDd = Math.Max(maxDd, (peak - e) / peak * 100);
            returns[i] = (double)(e / prev - 1);
            prev = e;
        }
        // Crypto trades all year, so annualise on calendar time. The risk-free rate is taken as zero.
        var perYear = TimeSpan.FromDays(365) / s.BarLength;
        var mean = returns.Average();
        var sd = Math.Sqrt(returns.Sum(r => (r - mean) * (r - mean)) / (returns.Length - 1));
        var down = Math.Sqrt(returns.Sum(r => r < 0 ? r * r : 0) / returns.Length);
        var wins = trades.Where(t => t.Pnl > 0).Select(t => t.Pnl).ToList();
        var losses = trades.Where(t => t.Pnl <= 0).Select(t => t.Pnl).ToList();
        var net = equity[^1].Equity - s.StartingCash;
        return new(net / s.StartingCash * 100, net, hold, maxDd,
            sd > 0 ? mean / sd * Math.Sqrt(perYear) : null,
            down > 0 ? mean / down * Math.Sqrt(perYear) : null,
            trades.Count,
            trades.Count > 0 ? 100m * wins.Count / trades.Count : null,
            losses.Sum() < 0 ? wins.Sum() / -losses.Sum() : null,
            trades.Count > 0 ? trades.Average(t => t.Pnl) : null,
            wins.Count > 0 ? wins.Average() : null,
            losses.Count > 0 ? losses.Average() : null,
            100m * barsHeld / equity.Count, fees);
    }
}
