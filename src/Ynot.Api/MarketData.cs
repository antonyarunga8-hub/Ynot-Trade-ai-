using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record ProviderStatus(string Provider, string State, DateTimeOffset? LastSuccess, string? LastError);

/// <summary>A replaceable market data source. Implementations throw rather than invent or reuse a price.</summary>
public interface IMarketData
{
    string Source { get; }
    DataStatus QuoteStatus { get; }
    ProviderStatus Status { get; }
    Task<Instrument> GetInstrument(string symbol, CancellationToken ct);
    Task<Quote> GetQuote(string symbol, CancellationToken ct);
    Task<IReadOnlyList<Candle>> GetCandles(string symbol, int granularity, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}

/// <summary>Coinbase Exchange public endpoints. They need no credentials and this adapter cannot place orders.</summary>
public sealed class CoinbaseMarketData(HttpClient http, ILogger<CoinbaseMarketData> log) : IMarketData
{
    public const int PageSize = 300;
    readonly ConcurrentDictionary<string, (Instrument Value, DateTimeOffset At)> instruments = new();
    readonly ConcurrentDictionary<string, (Task<Quote> Value, DateTimeOffset At)> quotes = new();
    volatile ProviderStatus status = new("Coinbase Exchange", "NotContacted", null, null);

    public string Source => "Coinbase Exchange";
    public DataStatus QuoteStatus => DataStatus.Live;
    public ProviderStatus Status => status;

    public async Task<Instrument> GetInstrument(string symbol, CancellationToken ct)
    {
        if (instruments.TryGetValue(symbol, out var cached) && DateTimeOffset.UtcNow - cached.At < TimeSpan.FromMinutes(5)) return cached.Value;
        using var doc = await Get($"products/{symbol}", ct);
        var r = doc.RootElement;
        var value = new Instrument(symbol, r.GetProperty("base_currency").GetString()!, r.GetProperty("quote_currency").GetString()!,
            Dec(r, "base_increment"), Dec(r, "quote_increment"), Dec(r, "min_market_funds"),
            r.GetProperty("status").GetString() == "online" && !r.GetProperty("trading_disabled").GetBoolean());
        instruments[symbol] = (value, DateTimeOffset.UtcNow);
        return value;
    }

    public Task<Quote> GetQuote(string symbol, CancellationToken ct)
    {
        // One request per symbol per second, shared by everyone. AsOf stays the provider's time, so caching never hides age.
        var now = DateTimeOffset.UtcNow;
        var entry = quotes.AddOrUpdate(symbol, _ => (Fetch(), now), (_, old) => now - old.At < TimeSpan.FromSeconds(1) ? old : (Fetch(), now));
        return entry.Value.WaitAsync(ct);

        async Task<Quote> Fetch()
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var doc = await Get($"products/{symbol}/ticker", CancellationToken.None, limit.Token);
            var r = doc.RootElement;
            return new(symbol, Dec(r, "bid"), Dec(r, "ask"), Dec(r, "price"), r.GetProperty("time").GetDateTimeOffset(), DateTimeOffset.UtcNow, Source, DataStatus.Live);
        }
    }

    public async Task<IReadOnlyList<Candle>> GetCandles(string symbol, int granularity, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        // The provider treats both ends as inclusive.
        var last = to.AddSeconds(-granularity);
        using var doc = await Get($"products/{symbol}/candles?granularity={granularity}&start={from.ToUnixTimeSeconds()}&end={last.ToUnixTimeSeconds()}", ct);
        return doc.RootElement.EnumerateArray()
            .Select(a => new Candle(DateTimeOffset.FromUnixTimeSeconds(a[0].GetInt64()), a[3].GetDecimal(), a[2].GetDecimal(), a[1].GetDecimal(), a[4].GetDecimal(), a[5].GetDecimal()))
            .Where(c => c.OpenTime >= from && c.OpenTime < to)
            .OrderBy(c => c.OpenTime).ToList();
    }

    async Task<JsonDocument> Get(string path, CancellationToken ct, CancellationToken limit = default)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, limit);
        try
        {
            using var response = await http.GetAsync(path, either.Token);
            response.EnsureSuccessStatusCode();
            var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(either.Token), cancellationToken: either.Token);
            status = new(Source, "Connected", DateTimeOffset.UtcNow, null);
            return doc;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            var reason = e is HttpRequestException { StatusCode: { } code } ? $"HTTP {(int)code}" : e.GetType().Name;
            log.LogWarning("Market data request {Path} failed: {Reason}", path, reason);
            status = new(Source, "ProviderUnavailable", status.LastSuccess, reason);
            throw new ApiError(503, "PROVIDER_UNAVAILABLE", $"{Source} did not return usable data ({reason}). No price is shown in its place.");
        }
    }

    static decimal Dec(JsonElement e, string name) => decimal.Parse(e.GetProperty(name).GetString()!, NumberStyles.Number, CultureInfo.InvariantCulture);
}

public sealed record CandleSet(IReadOnlyList<Candle> Candles, int Expected)
{
    public int Missing => Expected - Candles.Count;
}

/// <summary>Stores closed candles and asks the provider only for pages with missing bars. Gaps are reported, never filled in.</summary>
public sealed class CandleStore(Db db, IMarketData market, TimeProvider clock)
{
    public static readonly int[] Granularities = [300, 900, 3600, 21600, 86400];
    public const int MaxBars = 3000;

    sealed class Row
    {
        public DateTime OpenTime { get; init; }
        public decimal Open { get; init; }
        public decimal High { get; init; }
        public decimal Low { get; init; }
        public decimal Close { get; init; }
        public decimal Volume { get; init; }
    }

    /// <summary>Open time of the newest closed bar, allowing the provider a minute to settle it. Unfinished bars are never stored.</summary>
    public DateTimeOffset LatestBar(int granularity)
    {
        var settled = clock.GetUtcNow().ToUnixTimeSeconds() - 60;
        return DateTimeOffset.FromUnixTimeSeconds(settled - settled % granularity - granularity);
    }

    public async Task<CandleSet> Get(string symbol, int granularity, int bars, CancellationToken ct, int max = MaxBars)
    {
        if (!Granularities.Contains(granularity)) throw ApiError.Invalid("Unsupported timeframe.");
        if (bars < 50 || bars > max) throw ApiError.Invalid($"Request between 50 and {max} bars.");
        var to = LatestBar(granularity).AddSeconds(granularity);
        var from = to.AddSeconds(-(long)bars * granularity);

        var have = await Load(symbol, granularity, from, to, ct);
        if (have.Count < bars)
        {
            var known = have.Select(c => c.OpenTime).ToHashSet();
            for (var start = from; start < to; start = start.AddSeconds((long)CoinbaseMarketData.PageSize * granularity))
            {
                var end = start.AddSeconds((long)CoinbaseMarketData.PageSize * granularity);
                if (end > to) end = to;
                var complete = true;
                for (var t = start; t < end && complete; t = t.AddSeconds(granularity)) complete = known.Contains(t);
                if (complete) continue;
                var page = (await market.GetCandles(symbol, granularity, start, end, ct)).Where(c => c.IsWellFormed).ToList();
                await Save(symbol, granularity, page, ct);
            }
            have = await Load(symbol, granularity, from, to, ct);
        }
        return new(have, bars);
    }

    Task<List<Candle>> Load(string symbol, int granularity, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => db.Shared(async c =>
        (await c.QueryAsync<Row>("""
            SELECT open_time, open, high, low, close, volume FROM candles
            WHERE source = @Source AND symbol = @symbol AND granularity = @granularity AND open_time >= @from AND open_time < @to ORDER BY open_time
            """, new { market.Source, symbol, granularity, from = from.UtcDateTime, to = to.UtcDateTime }))
        .Select(r => new Candle(new(r.OpenTime), r.Open, r.High, r.Low, r.Close, r.Volume)).ToList(), ct);

    Task<int> Save(string symbol, int granularity, List<Candle> page, CancellationToken ct) => db.Shared(c => c.ExecuteAsync("""
        INSERT INTO candles (source, symbol, granularity, open_time, open, high, low, close, volume)
        SELECT @Source, @symbol, @granularity, * FROM unnest(@t, @o, @h, @l, @c, @v) ON CONFLICT DO NOTHING
        """, new
    {
        market.Source, symbol, granularity,
        t = page.Select(x => x.OpenTime.UtcDateTime).ToArray(), o = page.Select(x => x.Open).ToArray(), h = page.Select(x => x.High).ToArray(),
        l = page.Select(x => x.Low).ToArray(), c = page.Select(x => x.Close).ToArray(), v = page.Select(x => x.Volume).ToArray(),
    }), ct);
}
