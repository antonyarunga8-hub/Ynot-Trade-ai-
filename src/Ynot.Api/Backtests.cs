using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record BacktestRequest(
    string? Symbol, int Granularity, int Bars, StrategySpec? Strategy, decimal StartingCash = 10_000m,
    decimal FeePct = 0.6m, decimal HalfSpreadPct = 0.01m, decimal SlippagePct = 0.02m, decimal AllocationPct = 100m, decimal OutOfSamplePct = 30m);

public sealed class BacktestService(Db db, CandleStore candles, IMarketData market, MarketOptions options)
{
    sealed class Row
    {
        public Guid Id { get; init; }
        public string Symbol { get; init; } = "";
        public int Granularity { get; init; }
        public string Request { get; init; } = "";
        public string Result { get; init; } = "";
        public string DataSource { get; init; } = "";
        public string DataSha256 { get; init; } = "";
        public int Bars { get; init; }
        public int MissingBars { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    public async Task<Guid> Run(Actor a, BacktestRequest r, CancellationToken ct)
    {
        if (r.Symbol is null || !options.Symbols.Contains(r.Symbol)) throw ApiError.Invalid("Unknown instrument.");
        if (r.Strategy is null || !Enum.IsDefined(r.Strategy.Kind) || r.Strategy.Kind == StrategyKind.Model) throw ApiError.Invalid("Choose a strategy.");
        var errors = r.Strategy.Validate().ToList();
        void Range(string name, decimal v, decimal min, decimal max) { if (v < min || v > max) errors.Add($"{name} must be between {min} and {max}."); }
        Range("Starting cash", r.StartingCash, 100, 10_000_000);
        Range("Fee percent", r.FeePct, 0, 5);
        Range("Half spread percent", r.HalfSpreadPct, 0, 5);
        Range("Slippage percent", r.SlippagePct, 0, 5);
        Range("Allocation percent", r.AllocationPct, 1, 100);
        Range("Out-of-sample percent", r.OutOfSamplePct, 10, 50);
        if (errors.Count > 0) throw ApiError.Invalid(string.Join(" ", errors));

        var data = await candles.Get(r.Symbol, r.Granularity, r.Bars, ct);
        BacktestResult result;
        try
        {
            result = Backtester.Run(data.Candles, r.Strategy, new(r.StartingCash, r.FeePct / 100, r.HalfSpreadPct / 100, r.SlippagePct / 100, r.AllocationPct, r.OutOfSamplePct, TimeSpan.FromSeconds(r.Granularity)));
        }
        catch (ArgumentException e) { throw ApiError.Invalid(e.Message); }
        var id = Guid.CreateVersion7();
        return await db.Tenant(a.OrgId, a.UserId, async c =>
        {
            await c.ExecuteAsync("""
                INSERT INTO backtests (id, org_id, symbol, granularity, request, result, data_source, data_sha256, bars, missing_bars, created_by)
                VALUES (@id, @OrgId, @Symbol, @Granularity, @request::jsonb, @result::jsonb, @Source, @hash, @bars, @Missing, @UserId)
                """, new { id, a.OrgId, r.Symbol, r.Granularity, request = Json.Write(r), result = Json.Write(result), market.Source, hash = Fingerprint(data.Candles), bars = data.Candles.Count, data.Missing, a.UserId });
            await Db.Audit(c, a.OrgId, a.UserId, "backtest.run", id.ToString(), new { r.Symbol, strategy = r.Strategy.Kind });
            return id;
        }, ct);
    }

    public Task<IEnumerable<object>> List(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        (await c.QueryAsync<Row>("""
            SELECT id, symbol, granularity, request::text AS request, jsonb_build_object('in', result->'inSample'->'metrics', 'out', result->'outOfSample'->'metrics')::text AS result,
                   data_source, data_sha256, bars, missing_bars, created_at
            FROM backtests ORDER BY created_at DESC LIMIT 50
            """)).Select(View), ct);

    public Task<object> Get(Actor a, Guid id, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        View(await c.QuerySingleOrDefaultAsync<Row>("SELECT id, symbol, granularity, request::text AS request, result::text AS result, data_source, data_sha256, bars, missing_bars, created_at FROM backtests WHERE id = @id", new { id })
            ?? throw ApiError.NotFound("Backtest")), ct);

    static object View(Row r) => new
    {
        r.Id, r.Symbol, r.Granularity, Request = Json.Read<System.Text.Json.JsonElement>(r.Request), Result = Json.Read<System.Text.Json.JsonElement>(r.Result),
        r.DataSource, r.DataSha256, r.Bars, r.MissingBars, r.CreatedAt, Status = "Simulated",
    };

    /// <summary>Identifies the exact prices used, so a stored result can be reproduced and checked.</summary>
    public static string Fingerprint(IReadOnlyList<Candle> candles)
    {
        static string N(decimal d) => d.ToString("0.##################", CultureInfo.InvariantCulture);
        var text = string.Join('\n', candles.Select(c => $"{c.OpenTime.ToUnixTimeSeconds()},{N(c.Open)},{N(c.High)},{N(c.Low)},{N(c.Close)},{N(c.Volume)}"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
