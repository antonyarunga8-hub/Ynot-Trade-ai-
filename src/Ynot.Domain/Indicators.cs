namespace Ynot.Domain;

/// <summary>Each output aligns with its input. Null means there is not enough history yet, and no value uses a later bar.</summary>
public static class Indicators
{
    public static decimal?[] Sma(IReadOnlyList<decimal> x, int period)
    {
        Check(period);
        var r = new decimal?[x.Count];
        decimal sum = 0;
        for (var i = 0; i < x.Count; i++)
        {
            sum += x[i];
            if (i >= period) sum -= x[i - period];
            if (i >= period - 1) r[i] = sum / period;
        }
        return r;
    }

    /// <summary>Seeded with the simple average of the first <paramref name="period"/> values.</summary>
    public static decimal?[] Ema(IReadOnlyList<decimal> x, int period)
    {
        Check(period);
        var r = new decimal?[x.Count];
        if (x.Count < period) return r;
        var k = 2m / (period + 1);
        var ema = x.Take(period).Sum() / period;
        r[period - 1] = ema;
        for (var i = period; i < x.Count; i++) r[i] = ema = x[i] * k + ema * (1 - k);
        return r;
    }

    /// <summary>Relative strength index with Wilder smoothing.</summary>
    public static decimal?[] Rsi(IReadOnlyList<decimal> x, int period)
    {
        Check(period);
        var r = new decimal?[x.Count];
        if (x.Count <= period) return r;
        decimal gain = 0, loss = 0;
        for (var i = 1; i <= period; i++) Add(x[i] - x[i - 1], ref gain, ref loss);
        gain /= period; loss /= period;
        r[period] = Value(gain, loss);
        for (var i = period + 1; i < x.Count; i++)
        {
            decimal g = 0, l = 0;
            Add(x[i] - x[i - 1], ref g, ref l);
            gain = (gain * (period - 1) + g) / period;
            loss = (loss * (period - 1) + l) / period;
            r[i] = Value(gain, loss);
        }
        return r;
        static void Add(decimal d, ref decimal g, ref decimal l) { if (d > 0) g += d; else l -= d; }
        static decimal Value(decimal g, decimal l) => g + l == 0 ? 50m : 100m * g / (g + l);
    }

    /// <summary>Average true range with Wilder smoothing.</summary>
    public static decimal?[] Atr(IReadOnlyList<Candle> c, int period)
    {
        Check(period);
        var r = new decimal?[c.Count];
        decimal atr = 0;
        for (var i = 1; i < c.Count; i++)
        {
            var prev = c[i - 1].Close;
            var tr = Math.Max(c[i].High - c[i].Low, Math.Max(Math.Abs(c[i].High - prev), Math.Abs(c[i].Low - prev)));
            if (i <= period) { atr += tr / period; if (i == period) r[i] = atr; }
            else r[i] = atr = (atr * (period - 1) + tr) / period;
        }
        return r;
    }

    static void Check(int period) => ArgumentOutOfRangeException.ThrowIfLessThan(period, 1);
}
