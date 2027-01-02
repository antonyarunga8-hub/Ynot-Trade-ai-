using Dapper;
using Npgsql;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record ReadAlertsRequest(long UpTo);

/// <summary>Alerts are written in the same transaction as the event they describe, so one cannot exist without the other.</summary>
public sealed class AlertService(Db db)
{
    public Task<object> List(Actor a, int take, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        // Alerts from before someone joined count as read for them.
        const string unread = "x.created_at >= m.created_at AND NOT EXISTS (SELECT 1 FROM alert_reads r WHERE r.alert_id = x.id AND r.user_id = @UserId)";
        const string from = "FROM alerts x JOIN memberships m ON m.org_id = x.org_id AND m.user_id = @UserId";
        var count = await c.QuerySingleAsync<int>($"SELECT count(*)::int {from} WHERE {unread}", a);
        var items = await c.QueryAsync<(long Id, string Severity, string Message, DateTime At, bool Unread, string Source, Guid? BotId)>($"""
            SELECT x.id, x.severity, x.message, x.created_at, {unread}, coalesce(b.name, p.name), b.id
            {from} JOIN paper_accounts p ON p.id = x.account_id LEFT JOIN bots b ON b.account_id = x.account_id ORDER BY x.id DESC LIMIT @take
            """, new { a.UserId, take = Math.Clamp(take, 1, 100) });
        return (object)new { Unread = count, Items = items.Select(x => new { x.Id, x.Severity, x.Message, x.At, x.Unread, x.Source, x.BotId }) };
    }, ct);

    /// <summary>Marks what the person could see. Anything newer stays unread.</summary>
    public Task MarkRead(Actor a, long upTo, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, c => c.ExecuteAsync(
        "INSERT INTO alert_reads (org_id, user_id, alert_id) SELECT org_id, @UserId, id FROM alerts WHERE id <= @upTo ON CONFLICT DO NOTHING", new { a.UserId, upTo }), ct);

    internal static Task Raise(NpgsqlConnection c, Guid orgId, Guid accountId, bool critical, string message, string? key = null, string? unless = null) => c.ExecuteAsync(
        "INSERT INTO alerts (org_id, account_id, severity, message, dedupe_key) SELECT @orgId, @accountId, @severity, @message, @key WHERE NOT EXISTS (SELECT 1 FROM alerts WHERE dedupe_key = @unless) ON CONFLICT DO NOTHING",
        new { orgId, accountId, severity = critical ? "Critical" : "Warning", message, key, unless });

    /// <summary>Warns at 80% of a loss limit and again when it is reached, but not on the way back. Uses the same figures as the risk engine.</summary>
    internal static async Task CheckLimits(NpgsqlConnection c, Guid orgId, Guid accountId, RiskPolicy p, decimal equity, decimal peak, decimal dayOpening, string day)
    {
        var loss = dayOpening - equity;
        if (loss >= p.MaxDailyLoss * 0.8m)
        {
            var reached = loss >= p.MaxDailyLoss;
            await Raise(c, orgId, accountId, reached, FormattableString.Invariant($"Today's loss is {loss:N2}. The limit is {p.MaxDailyLoss:N2}. ") + (reached ? "Buying is blocked until the loss is smaller or the next UTC day starts." : "Buying stops at the limit."),
                Key(reached), reached ? null : Key(true));
            string Key(bool r) => FormattableString.Invariant($"loss:{r}:{accountId}:{day}:{p.MaxDailyLoss:0.##}");
        }
        var drop = peak > 0 ? (peak - equity) / peak * 100 : 0;
        if (drop >= p.MaxDrawdownPct * 0.8m)
        {
            var reached = drop >= p.MaxDrawdownPct;
            await Raise(c, orgId, accountId, reached, FormattableString.Invariant($"The account is {drop:0.0}% below its peak. The limit is {p.MaxDrawdownPct:0.##}%. ") + (reached ? "Buying is blocked until the account recovers." : "Buying stops at the limit."),
                Key(reached), reached ? null : Key(true));
            string Key(bool r) => FormattableString.Invariant($"drop:{r}:{accountId}:{peak:0.##}:{p.MaxDrawdownPct:0.##}");
        }
    }
}

public sealed class HistoryService(Db db, CandleStore candles)
{
    const int Target = 500;

    public async Task<object> Get(Actor a, Guid accountId, CancellationToken ct)
    {
        var (cash, created, trades) = await db.Tenant(a.OrgId, a.UserId, async c =>
        {
            var account = await c.QuerySingleOrDefaultAsync<(decimal Cash, DateTime Created)?>("SELECT starting_cash, created_at FROM paper_accounts WHERE id = @accountId", new { accountId }) ?? throw ApiError.NotFound("Paper account");
            var rows = await c.QueryAsync<(DateTime At, string Symbol, string Side, decimal Quantity, decimal Price, decimal Fee)>(
                "SELECT executed_at, symbol, side, quantity, price, fee FROM executions WHERE account_id = @accountId ORDER BY executed_at, id", new { accountId });
            return (account.Cash, new DateTimeOffset(account.Created), rows.Select(x => new Trade(new(x.At), x.Symbol, Enum.Parse<Side>(x.Side), x.Quantity, x.Price, x.Fee)).ToList());
        }, ct);

        // The finest bars that still cover the account's whole life with a chart-sized number of points.
        int Bars(int size) => (int)Math.Max(0, (candles.LatestBar(size).AddSeconds(size) - created).TotalSeconds / size) + 1;
        var g = CandleStore.Granularities.FirstOrDefault(x => Bars(x) <= Target, CandleStore.Granularities[^1]);
        var bars = Math.Clamp(Bars(g), 50, CandleStore.MaxBars);
        var end = candles.LatestBar(g).AddSeconds(g);
        var closes = new Dictionary<string, IReadOnlyDictionary<DateTimeOffset, decimal>>();
        foreach (var symbol in trades.Select(t => t.Symbol).Distinct())
            closes[symbol] = (await candles.Get(symbol, g, bars, ct)).Candles.ToDictionary(x => x.OpenTime.AddSeconds(g), x => x.Close);
        var h = AccountHistory.Build(cash, created, trades, Enumerable.Range(0, bars).Select(i => end.AddSeconds(-(long)i * g)), closes);
        return new { Granularity = g, h.Points, h.Missing, h.MaxDrawdownPct };
    }
}
