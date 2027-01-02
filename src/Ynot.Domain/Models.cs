namespace Ynot.Domain;

public enum ModelKind { Logistic, BoostedTrees }

/// <summary>What a model sees about one bar. Every value uses that bar and earlier ones only.</summary>
public static class Features
{
    public const int Version = 1, Warmup = 50;
    public static readonly string[] Names =
        ["Last bar's move", "Move over 3 bars", "Move over 12 bars", "Move over 24 bars", "RSI", "Distance from 20-bar average", "20-bar against 50-bar average", "Average range", "Volume against normal", "Close within the bar"];

    /// <summary>Null until there is enough history. Live use and training both call this, so they cannot differ.</summary>
    public static double[]?[] Build(IReadOnlyList<Candle> c)
    {
        var closes = c.Select(x => x.Close).ToArray();
        var (rsi, fast, slow, atr) = (Indicators.Rsi(closes, 14), Indicators.Sma(closes, 20), Indicators.Sma(closes, 50), Indicators.Atr(c, 14));
        var volume = Indicators.Sma(c.Select(x => x.Volume).ToArray(), 20);
        var log = closes.Select(x => Math.Log((double)x)).ToArray();
        var result = new double[]?[c.Count];
        for (var i = Warmup; i < c.Count; i++)
        {
            // Moves are measured in units of recent volatility, so calm and wild periods compare.
            double mean = (log[i] - log[i - 24]) / 24, sum = 0;
            for (var j = i - 23; j <= i; j++) sum += Math.Pow(log[j] - log[j - 1] - mean, 2);
            var vol = Math.Max(Math.Sqrt(sum / 23), 1e-6);
            double Move(int bars) => (log[i] - log[i - bars]) / (vol * Math.Sqrt(bars));
            var (close, range) = ((double)closes[i], (double)(c[i].High - c[i].Low));
            double[] x =
            [
                Move(1), Move(3), Move(12), Move(24), (double)rsi[i]!.Value / 100 - 0.5,
                (close / (double)fast[i]!.Value - 1) / vol, ((double)(fast[i]!.Value / slow[i]!.Value) - 1) / vol, (double)atr[i]!.Value / close / vol,
                Math.Log(((double)c[i].Volume + 1e-9) / ((double)volume[i]!.Value + 1e-9)), range > 0 ? (close - (double)c[i].Low) / range - 0.5 : 0,
            ];
            result[i] = Array.ConvertAll(x, v => Math.Clamp(v, -20, 20));
        }
        return result;
    }
}

public sealed record ModelTree(int[] Feature, double[] Threshold, int[] Left, int[] Right, double[] Value);

/// <summary>A trained model as plain numbers. Loading one never runs code.</summary>
public sealed record ModelArtifact(
    ModelKind Kind, double[] Mean, double[] Scale, double[] Coefficients, double Intercept, ModelTree[] Trees,
    double BuyAt = 0.55, double SellBelow = 0.50, int FeatureVersion = Features.Version)
{
    public void Check()
    {
        var n = Features.Names.Length;
        bool Numbers(double[] x, int length) => x.Length == length && x.All(double.IsFinite);
        var ok = FeatureVersion == Features.Version && double.IsFinite(Intercept) && BuyAt is > 0 and < 1 && SellBelow > 0 && SellBelow <= BuyAt && (Kind == ModelKind.Logistic
            ? Numbers(Mean, n) && Numbers(Scale, n) && Scale.All(s => s > 0) && Numbers(Coefficients, n) && Trees.Length == 0
            : Trees.Length is > 0 and <= 1000 && Trees.All(t => t.Feature.Length is > 0 and <= 1000 && new[] { t.Left.Length, t.Right.Length }.All(l => l == t.Feature.Length)
                && Numbers(t.Threshold, t.Feature.Length) && Numbers(t.Value, t.Feature.Length)
                // Children always come later in the list, so walking a tree must end.
                && Enumerable.Range(0, t.Feature.Length).All(i => t.Left[i] < 0 || t.Left[i] > i && t.Right[i] > i && t.Left[i] < t.Feature.Length && t.Right[i] < t.Feature.Length && t.Feature[i] >= 0 && t.Feature[i] < n)));
        if (!ok) throw new InvalidOperationException("The model file is not valid.");
    }

    /// <summary>Estimated chance that the price rises over the model's horizon.</summary>
    public double Probability(double[] x)
    {
        var score = Intercept;
        if (Kind == ModelKind.Logistic) for (var i = 0; i < x.Length; i++) score += Coefficients[i] * (x[i] - Mean[i]) / Scale[i];
        else foreach (var t in Trees)
        {
            var node = 0;
            while (t.Left[node] >= 0) node = (float)x[t.Feature[node]] <= t.Threshold[node] ? t.Left[node] : t.Right[node]; // the trainer also compares in single precision
            score += t.Value[node];
        }
        return 1 / (1 + Math.Exp(-score));
    }

    /// <summary>Buys on a clear forecast and holds until the forecast turns. Both levels are fixed and never tuned to the test.</summary>
    public bool Hold(double probability, bool holding) => probability >= BuyAt || holding && probability >= SellBelow;
}

public sealed record ModelFold(DateTimeOffset From, DateTimeOffset To, int TrainingRows, double LogLoss, double GuessLogLoss, double AccuracyPct, double GuessAccuracyPct, decimal ReturnPct);
public sealed record ModelCheck(string Name, bool Passed, string Detail);
public sealed record ModelComparison(string Name, decimal ReturnPct, decimal MaxDrawdownPct, int Trades, decimal Fees);
public sealed record ModelReport(
    int Attempt, double PValue, double RequiredPValue, double LogLoss, double GuessLogLoss, double AccuracyPct, double GuessAccuracyPct,
    IReadOnlyList<ModelFold> Folds, IReadOnlyList<ModelComparison> Comparisons, IReadOnlyList<ModelCheck> Checks, IReadOnlyList<EquityPoint> Equity, IReadOnlyList<EquityPoint> HoldEquity)
{
    public bool Passed => Checks.All(c => c.Passed);
}

/// <summary>Fits on labelled rows and returns the model with its probabilities for the probe rows.</summary>
public delegate Task<(ModelArtifact Model, double[] Probabilities)> FitModel(double[][] rows, bool[] labels, double[][] probe);

/// <summary>
/// Walk-forward test. The second half of the history is split into periods. Each period is forecast by a model trained only on
/// outcomes already known when it began, and the forecasts are then traded with costs.
/// </summary>
public static class ModelLab
{
    public const int Periods = 5, MinTrades = 10;

    public static async Task<(ModelReport Report, ModelArtifact Final)> Evaluate(IReadOnlyList<Candle> c, int horizon, int attempt, BacktestSettings s, FitModel fit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        for (var i = 1; i < c.Count; i++) if (c[i].OpenTime <= c[i - 1].OpenTime) throw new ArgumentException("Candles must be in strict time order without duplicates.");
        if (c.Count < 800) throw new ArgumentException("Not enough history: a model needs at least 800 bars.");
        var x = Features.Build(c);
        // A decision at the close of bar i trades at the next open, so that is where its outcome starts.
        bool Rose(int i) => c[i + 1 + horizon].Open > c[i + 1].Open;
        var (first, start, end, labelled) = (Features.Warmup, Features.Warmup + (c.Count - Features.Warmup) / 2, c.Count - 1, c.Count - 1 - horizon);

        var probability = new double[c.Count];
        var gain = new List<double>();
        var signals = new bool?[c.Count];
        var parts = new List<(int From, int To, int Rows, double Loss, double Guess, int Right, int GuessRight, int Scored)>();
        var holding = false;
        for (var k = 0; k < Periods; k++)
        {
            var (from, to) = (start + (end - start) * k / Periods, start + (end - start) * (k + 1) / Periods);
            var (model, share) = await Fit(first, from - horizon - 1, from, to);
            double loss = 0, guess = 0; int right = 0, guessRight = 0, scored = 0;
            for (var i = from; i < to; i++)
            {
                var p = probability[i] = model.Probability(x[i]!);
                signals[i] = holding = model.Hold(p, holding);
                if (i >= labelled) continue; // the outcome is not known yet
                var rose = Rose(i);
                var (l, g) = (Loss(p, rose), Loss(share, rose));
                loss += l; guess += g; scored++; gain.Add(g - l);
                if (p > 0.5 == rose) right++;
                if (share > 0.5 == rose) guessRight++;
            }
            parts.Add((from, to, from - horizon - 1 - first, loss, guess, right, guessRight, scored));
        }
        var (final, _) = await Fit(first, labelled, c.Count - 50, c.Count);

        var model0 = Backtester.RunSignals(c, signals, start + 1, c.Count, s);
        var hold = Backtester.RunSignals(c, [.. Enumerable.Repeat<bool?>(true, c.Count)], start + 1, c.Count, s);
        var sma = Backtester.RunSignals(c, new StrategySpec(StrategyKind.SmaCross).Signals(c), start + 1, c.Count, s);
        var rsi = Backtester.RunSignals(c, new StrategySpec(StrategyKind.RsiReversion).Signals(c), start + 1, c.Count, s);
        decimal Worth(int bar) => bar == start ? s.StartingCash : model0.Equity[bar - start - 1].Equity;
        var folds = parts.Select(p => new ModelFold(c[p.From].OpenTime, c[p.To].OpenTime, p.Rows, p.Loss / p.Scored, p.Guess / p.Scored,
            100.0 * p.Right / p.Scored, 100.0 * p.GuessRight / p.Scored, (Worth(p.To) / Worth(p.From) - 1) * 100)).ToList();

        // Trying many models finds lucky ones, so each further attempt must clear a stricter bar (Bonferroni).
        var (pValue, required) = (ChanceOfLuck(gain, horizon), 0.05 / attempt);
        decimal Return(Segment r) => r.Metrics.TotalReturnPct;
        static ModelComparison Row(string name, Segment r) => new(name, r.Metrics.TotalReturnPct, r.Metrics.MaxDrawdownPct, r.Metrics.Trades, r.Metrics.TotalFees);
        var (bestRule, good, total) = (Math.Max(Return(sma), Return(rsi)), folds.Count(f => f.ReturnPct > 0), gain.Count);
        ModelCheck[] checks =
        [
            new("Forecasts better than guessing", pValue < required, FormattableString.Invariant($"Chance of luck {pValue:0.0000}, must be below {required:0.0000} on attempt {attempt}.")),
            new("Makes money after costs", Return(model0) > 0, FormattableString.Invariant($"Return {Return(model0):0.00}%.")),
            new("Beats buy and hold", Return(model0) > Return(hold), FormattableString.Invariant($"{Return(model0):0.00}% against {Return(hold):0.00}%.")),
            new("Beats the simple rules", Return(model0) > bestRule, FormattableString.Invariant($"{Return(model0):0.00}% against {bestRule:0.00}% for the better rule.")),
            new("Works in most periods", good > Periods / 2, $"Gained in {good} of {Periods} periods."),
            new("Enough trades to judge", model0.Metrics.Trades >= MinTrades, $"{model0.Metrics.Trades} trades, needs {MinTrades}."),
        ];
        return (new(attempt, pValue, required, parts.Sum(p => p.Loss) / total, parts.Sum(p => p.Guess) / total, 100.0 * parts.Sum(p => p.Right) / total, 100.0 * parts.Sum(p => p.GuessRight) / total,
            folds, [Row("Model", model0), Row("Buy and hold", hold), Row("Moving averages 20/50", sma), Row("RSI 14, 30/55", rsi)], checks, Thin(model0.Equity), Thin(hold.Equity)), final);

        async Task<(ModelArtifact, double)> Fit(int a, int b, int probeFrom, int probeTo)
        {
            var labels = Enumerable.Range(a, b - a).Select(Rose).ToArray();
            var share = labels.Count(l => l) / (double)labels.Length;
            if (share is < 0.01 or > 0.99) throw new ArgumentException("Prices barely changed direction in this history, so there is nothing to learn.");
            var probe = x[probeFrom..probeTo];
            var (model, expected) = await fit(x[a..b]!, labels, probe!);
            model.Check();
            // The trainer's own predictions prove that this code reads the model the same way.
            if (expected.Length != probe.Length || probe.Where((row, i) => !(Math.Abs(model.Probability(row!) - expected[i]) < 1e-6)).Any())
                throw new InvalidOperationException("The trainer and the API disagree about this model's predictions.");
            return (model, share);
        }
    }

    static double Loss(double p, bool rose) => -Math.Log(Math.Clamp(rose ? p : 1 - p, 1e-9, 1));
    static IReadOnlyList<EquityPoint> Thin(IReadOnlyList<EquityPoint> e) { var step = e.Count / 400 + 1; return e.Where((_, i) => i % step == 0 || i == e.Count - 1).ToList(); }

    /// <summary>One-sided p-value that the average gain is not above zero. Neighbouring outcomes overlap, which Newey-West errors allow for.</summary>
    public static double ChanceOfLuck(IReadOnlyList<double> gain, int horizon)
    {
        var (n, mean) = (gain.Count, gain.Average());
        var d = gain.Select(g => g - mean).ToArray();
        var lags = Math.Min(n - 1, Math.Max(2 * horizon, (int)Math.Cbrt(n)));
        var variance = d.Sum(v => v * v) / n;
        for (var lag = 1; lag <= lags; lag++)
        {
            double sum = 0;
            for (var i = lag; i < n; i++) sum += d[i] * d[i - lag];
            variance += 2 * (1 - lag / (lags + 1.0)) * sum / n;
        }
        return variance > 1e-18 ? UpperTail(mean / Math.Sqrt(variance / n)) : 1;
    }

    /// <summary>Normal upper tail, using the Numerical Recipes erfc fit (relative error below 1.2e-7).</summary>
    public static double UpperTail(double z)
    {
        var a = Math.Abs(z) / Math.Sqrt(2);
        var t = 1 / (1 + 0.5 * a);
        double[] k = [0.17087277, -0.82215223, 1.48851587, -1.13520398, 0.27886807, -0.18628806, 0.09678418, 0.37409196, 1.00002368, -1.26551223];
        var erfc = t * Math.Exp(-a * a + k.Aggregate((sum, next) => sum * t + next));
        return z >= 0 ? erfc / 2 : 1 - erfc / 2;
    }
}
