using System.Text.Json;
using System.Text.Json.Serialization;
using Ynot.Domain;

/// <summary>All prices here are synthetic and exist only to test the method.</summary>
public class ModelTests
{
    static readonly BacktestSettings Costs = new(10_000m, 0.006m, 0.0001m, 0.0002m, 100, 50, TimeSpan.FromHours(1));

    static List<Candle> Prices(int n, int seed, Func<int, double> drift, double noise = 0.01)
    {
        var r = new Random(seed);
        double Normal() => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
        decimal price = 100;
        return Enumerable.Range(0, n).Select(i =>
        {
            var open = price;
            price = Math.Round(price * (decimal)Math.Exp(drift(i) + noise * Normal()), 6);
            return new Candle(DateTimeOffset.UnixEpoch.AddHours(i), open, Math.Max(open, price) * 1.001m, Math.Min(open, price) * 0.999m, price, 100 + r.Next(50));
        }).ToList();
    }
    static List<Candle> Walk(int n, int seed) => Prices(n, seed, _ => 0);
    /// <summary>Long alternating trends, which the features can see.</summary>
    static List<Candle> Trends(int n, int seed) => Prices(n, seed, i => i / 40 % 2 == 0 ? 0.01 : -0.01);

    /// <summary>A small real logistic regression, so these tests need no Python.</summary>
    static Task<(ModelArtifact, double[])> Fit(double[][] x, bool[] y, double[][] probe)
    {
        var (n, k) = (x.Length, x[0].Length);
        var mean = Enumerable.Range(0, k).Select(j => x.Average(r => r[j])).ToArray();
        var scale = Enumerable.Range(0, k).Select(j => Math.Max(Math.Sqrt(x.Average(r => Math.Pow(r[j] - mean[j], 2))), 1e-9)).ToArray();
        var z = x.Select(r => r.Select((v, j) => (v - mean[j]) / scale[j]).ToArray()).ToArray();
        var w = new double[k]; double b = 0;
        for (var step = 0; step < 150; step++)
        {
            var g = new double[k]; double gb = 0;
            for (var i = 0; i < n; i++)
            {
                var s = b; for (var j = 0; j < k; j++) s += w[j] * z[i][j];
                var e = 1 / (1 + Math.Exp(-s)) - (y[i] ? 1 : 0);
                gb += e / n; for (var j = 0; j < k; j++) g[j] += e * z[i][j] / n;
            }
            b -= 0.5 * gb; for (var j = 0; j < k; j++) w[j] -= 0.5 * (g[j] + 0.01 * w[j]);
        }
        var model = new ModelArtifact(ModelKind.Logistic, mean, scale, w, b, []);
        return Task.FromResult((model, probe.Select(model.Probability).ToArray()));
    }

    [Fact] public void Features_never_use_a_later_bar()
    {
        var c = Walk(300, 1);
        var full = Features.Build(c);
        for (var n = 51; n <= 300; n += 31) Assert.Equal(full[n - 1], Features.Build(c.Take(n).ToList())[^1]);
        Assert.Null(full[49]); Assert.Equal(Features.Names.Length, full[50]!.Length);
    }

    [Fact] public void A_bots_shorter_history_gives_the_same_features()
    {
        var c = Walk(3000, 2);
        Assert.All(Features.Build(c)[^1]!.Zip(Features.Build(c.TakeLast(500).ToList())[^1]!), p => Assert.Equal(p.First, p.Second, 1e-9));
    }

    [Fact] public async Task Training_sees_nothing_from_the_period_it_is_tested_on()
    {
        const int horizon = 6;
        var c = Walk(1500, 3);
        List<(double[][] X, bool[] Y)> a = [], b = [];
        await ModelLab.Evaluate(c, horizon, 1, Costs, (x, y, p) => { a.Add((x, y)); return Fit(x, y, p); });
        // Rewrite every price from the start of the first test period. Its training data must not change at all.
        var start = Features.Warmup + (c.Count - Features.Warmup) / 2;
        var other = Walk(1500, 99);
        var changed = c.Select((k, i) => i < start ? k : other[i] with { Open = other[i].Open * 3, High = other[i].High * 3, Low = other[i].Low * 3, Close = other[i].Close * 3 }).ToList();
        await ModelLab.Evaluate(changed, horizon, 1, Costs, (x, y, p) => { b.Add((x, y)); return Fit(x, y, p); });
        Assert.Equal(a[0].X, b[0].X); Assert.Equal(a[0].Y, b[0].Y);
        Assert.NotEqual(a[1].Y, b[1].Y);
        Assert.Equal(6, a.Count);
    }

    [Fact] public async Task A_real_pattern_passes_every_check()
    {
        var (report, model) = await ModelLab.Evaluate(Trends(3000, 4), 1, 1, Costs, Fit);
        Assert.True(report.Passed, string.Join("\n", report.Checks));
        Assert.True(report.LogLoss < report.GuessLogLoss);
        Assert.True(report.Equity[^1].Equity > 10_000);
        model.Check();
    }

    [Fact] public async Task Random_prices_are_not_approved_and_luck_is_measured_fairly()
    {
        var reports = await Task.WhenAll(Enumerable.Range(100, 80).Select(seed => Task.Run(async () => (await ModelLab.Evaluate(Walk(1000, seed), 6, 1, Costs, Fit)).Report)));
        Assert.DoesNotContain(reports, r => r.Passed);
        // About 5% may fall below 0.05 by chance. Far more would mean the measure is too generous.
        Assert.InRange(reports.Count(r => r.PValue < 0.05), 0, 9);
    }

    [Fact] public async Task Each_further_attempt_needs_stronger_evidence()
    {
        var c = Trends(1500, 5);
        var first = (await ModelLab.Evaluate(c, 1, 1, Costs, Fit)).Report;
        var later = (await ModelLab.Evaluate(c, 1, 20, Costs, Fit)).Report;
        Assert.Equal(first.PValue, later.PValue);
        Assert.Equal(0.05, first.RequiredPValue); Assert.Equal(0.0025, later.RequiredPValue, 10);
    }

    [Fact] public async Task A_model_read_differently_from_the_trainer_is_refused() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => ModelLab.Evaluate(Walk(1000, 6), 1, 1, Costs, async (x, y, p) => { var (m, e) = await Fit(x, y, p); e[3] += 0.001; return (m, e); }));

    [Fact] public async Task Flat_prices_and_short_history_are_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ModelLab.Evaluate(Prices(1000, 1, _ => 0, 0), 1, 1, Costs, Fit));
        await Assert.ThrowsAsync<ArgumentException>(() => ModelLab.Evaluate(Walk(500, 1), 1, 1, Costs, Fit));
    }

    [Fact] public void Damaged_models_are_refused()
    {
        var n = Features.Names.Length;
        var good = new ModelArtifact(ModelKind.Logistic, new double[n], [.. Enumerable.Repeat(1.0, n)], new double[n], 0, []);
        good.Check();
        ModelTree tree = new([0, -2, -2], [0.5, -2, -2], [1, -1, -1], [2, -1, -1], [0, -1, 1]);
        var trees = new ModelArtifact(ModelKind.BoostedTrees, [], [], [], 0, [tree]);
        trees.Check();
        foreach (var bad in new[]
        {
            good with { Coefficients = new double[3] }, good with { Intercept = double.NaN }, good with { Scale = new double[n] }, good with { FeatureVersion = 99 },
            trees with { Trees = [] }, trees with { Trees = [tree with { Left = [0, -1, -1] }] }, trees with { Trees = [tree with { Right = [9, -1, -1] }] }, trees with { Trees = [tree with { Feature = [50, -2, -2] }] },
        }) Assert.Throws<InvalidOperationException>(bad.Check);
    }

    sealed record Golden(ModelArtifact Model, double[][] Rows, double[] Probabilities);
    [Fact] public void Python_models_give_the_same_predictions_here()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var cases = JsonSerializer.Deserialize<Golden[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden-models.json")), options)!;
        Assert.Equal([ModelKind.Logistic, ModelKind.BoostedTrees], cases.Select(x => x.Model.Kind));
        foreach (var g in cases) { g.Model.Check(); Assert.All(g.Rows.Zip(g.Probabilities), p => Assert.Equal(p.Second, g.Model.Probability(p.First), 1e-9)); }
    }

    [Theory, InlineData(0, 0.5), InlineData(1.644854, 0.05), InlineData(3.090232, 0.001), InlineData(-1.959964, 0.975)]
    public void Normal_tail_matches_published_values(double z, double p) => Assert.Equal(p, ModelLab.UpperTail(z), 1e-6);
}
