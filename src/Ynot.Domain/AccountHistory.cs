namespace Ynot.Domain;

public sealed record Trade(DateTimeOffset At, string Symbol, Side Side, decimal Quantity, decimal Price, decimal Fee);

/// <summary>
/// Rebuilds what an account was worth at each bar close from its trades and real closing prices.
/// A time without a price for something held is left out and counted, never estimated.
/// </summary>
public sealed record AccountHistory(IReadOnlyList<EquityPoint> Points, int Missing, decimal MaxDrawdownPct)
{
    public static AccountHistory Build(decimal startingCash, DateTimeOffset created, IEnumerable<Trade> trades, IEnumerable<DateTimeOffset> closeTimes,
        IReadOnlyDictionary<string, IReadOnlyDictionary<DateTimeOffset, decimal>> closes)
    {
        var points = new List<EquityPoint> { new(created, startingCash) };
        var queue = new Queue<Trade>(trades.OrderBy(t => t.At));
        var held = new Dictionary<string, decimal>();
        decimal cash = startingCash, peak = startingCash, worst = 0;
        var missing = 0;
        foreach (var time in closeTimes.Where(t => t > created).Order())
        {
            while (queue.TryPeek(out var t) && t.At <= time)
            {
                queue.Dequeue();
                var sign = t.Side == Side.Buy ? 1 : -1;
                cash -= sign * t.Quantity * t.Price + t.Fee;
                held[t.Symbol] = held.GetValueOrDefault(t.Symbol) + sign * t.Quantity;
            }
            var equity = cash;
            var priced = true;
            foreach (var (symbol, quantity) in held.Where(h => h.Value != 0))
                if (closes.TryGetValue(symbol, out var prices) && prices.TryGetValue(time, out var close)) equity += quantity * close; else priced = false;
            if (!priced) { missing++; continue; }
            points.Add(new(time, equity));
            peak = Math.Max(peak, equity);
            if (peak > 0) worst = Math.Max(worst, (peak - equity) / peak * 100);
        }
        return new(points, missing, worst);
    }
}
