using Dapper;
using Npgsql;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record StrategyRequest(string? Name, StrategySpec? Spec);
public sealed record BotRequest(string? Name, Guid StrategyVersionId, string? Symbol, int Granularity, decimal StartingCash, decimal AllocationPct = 95m);

public sealed class BotRow
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public Guid AccountId { get; init; }
    public Guid StrategyVersionId { get; init; }
    public string StrategyName { get; init; } = "";
    public int StrategyVersion { get; init; }
    public string Spec { get; init; } = "";
    public string Symbol { get; init; } = "";
    public int Granularity { get; init; }
    public decimal AllocationPct { get; init; }
    public int ConfigVersion { get; init; }
    public string Status { get; init; } = "";
    public string Note { get; init; } = "";
    public Guid? StartedBy { get; init; }
    public DateTime? LastBar { get; init; }
    public DateTime? LastHeartbeat { get; init; }
    public DateTime? ProblemSince { get; init; }
    public decimal StartingCash { get; init; }
    public decimal Cash { get; init; }
    public decimal RealizedPnl { get; init; }
    public decimal Fees { get; init; }
    public int ClosedTrades { get; init; }
    public int Wins { get; init; }
}

public sealed class BotService(Db db, MarketOptions options)
{
    const int MaxBots = 20;

    public const string Select = """
        SELECT b.*, s.name AS strategy_name, v.version AS strategy_version, v.spec::text AS spec, a.starting_cash, a.cash, x.*
        FROM bots b JOIN strategy_versions v ON v.id = b.strategy_version_id JOIN strategies s ON s.id = v.strategy_id JOIN paper_accounts a ON a.id = b.account_id
        CROSS JOIN LATERAL (SELECT coalesce(sum(e.realized_pnl), 0) AS realized_pnl, coalesce(sum(e.fee), 0) AS fees,
          count(*) FILTER (WHERE e.side = 'Sell')::int AS closed_trades, count(*) FILTER (WHERE e.side = 'Sell' AND e.realized_pnl > 0)::int AS wins
          FROM executions e WHERE e.account_id = b.account_id) x
        """;

    public Task<IEnumerable<object>> ListStrategies(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        (await c.QueryAsync<(Guid Id, string Name, Guid VersionId, int Version, string Spec, DateTime CreatedAt)>("""
            SELECT s.id, s.name, v.id, v.version, v.spec::text, v.created_at FROM strategies s JOIN strategy_versions v ON v.strategy_id = s.id ORDER BY s.created_at DESC, v.version DESC
            """)).GroupBy(x => (x.Id, x.Name)).Select(g => (object)new
        {
            g.Key.Id, g.Key.Name, Versions = g.Select(v => new { Id = v.VersionId, v.Version, Spec = Json.Read<StrategySpec>(v.Spec), v.CreatedAt }),
        }), ct);

    public async Task<Guid> CreateStrategy(Actor a, StrategyRequest r, CancellationToken ct)
    {
        var name = Name(r.Name, 60);
        return await SaveStrategy(a, name, Valid(r.Spec), ct);
    }

    /// <summary>The only way to turn a model into a strategy, and only for one that passed its tests.</summary>
    public Task<Guid> CreateModelStrategy(Actor a, Guid modelId, ModelStrategyRequest r, CancellationToken ct) =>
        SaveStrategy(a, Name(r.Name, 60), new(StrategyKind.Model, ModelId: modelId), ct);

    async Task<Guid> SaveStrategy(Actor a, string name, StrategySpec spec, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        try
        {
            return await db.Tenant(a.OrgId, a.UserId, async c =>
            {
                if (spec.Kind == StrategyKind.Model && await ModelService.Usable(c, spec.ModelId) is null) throw NotApproved();
                await c.ExecuteAsync("INSERT INTO strategies (id, org_id, name, created_by) VALUES (@id, @OrgId, @name, @UserId)", new { id, a.OrgId, name, a.UserId });
                await InsertVersion(c, a, id, 1, spec);
                return id;
            }, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation) { throw new ApiError(409, "NAME_IN_USE", "A strategy with this name already exists."); }
    }

    public async Task<int> AddVersion(Actor a, Guid strategyId, StrategyRequest r, CancellationToken ct)
    {
        var spec = Valid(r.Spec);
        try
        {
            return await db.Tenant(a.OrgId, a.UserId, async c =>
            {
                var version = await c.QuerySingleAsync<int?>("SELECT max(version) + 1 FROM strategy_versions WHERE strategy_id = @strategyId", new { strategyId }) ?? throw ApiError.NotFound("Strategy");
                await InsertVersion(c, a, strategyId, version, spec);
                return version;
            }, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation) { throw new ApiError(409, "VERSION_CONFLICT", "Someone else just saved a version. Reload and try again."); }
    }

    static async Task InsertVersion(NpgsqlConnection c, Actor a, Guid strategyId, int version, StrategySpec spec)
    {
        await c.ExecuteAsync("INSERT INTO strategy_versions (id, org_id, strategy_id, version, spec, created_by) VALUES (@id, @OrgId, @strategyId, @version, @spec::jsonb, @UserId)",
            new { id = Guid.CreateVersion7(), a.OrgId, strategyId, version, spec = Json.Write(spec), a.UserId });
        await Db.Audit(c, a.OrgId, a.UserId, "strategy.version_saved", strategyId.ToString(), new { version, spec });
    }

    public Task<IEnumerable<object>> List(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        (await c.QueryAsync<BotRow>(Select + " ORDER BY b.created_at DESC")).Select(b => (object)new
        {
            b.Id, b.Name, b.AccountId, b.StrategyVersionId, b.StrategyName, b.StrategyVersion, Spec = Json.Read<StrategySpec>(b.Spec), b.Symbol, b.Granularity, b.AllocationPct,
            b.ConfigVersion, b.Status, b.Note, b.LastBar, b.LastHeartbeat, b.StartingCash, b.RealizedPnl, b.Fees, b.ClosedTrades, b.Wins,
            // A running bot that has stopped reporting is a fault, and is shown as one.
            Responding = b.Status != "Running" || b.LastHeartbeat > DateTime.UtcNow.AddSeconds(-90),
        }), ct);

    public Task<IEnumerable<object>> Events(Actor a, Guid botId, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        (await c.QueryAsync<(long Id, string Kind, string Message, DateTime? Bar, DateTime At)>("SELECT id, kind, message, bar, created_at FROM bot_events WHERE bot_id = @botId ORDER BY id DESC LIMIT 100", new { botId }))
        .Select(e => (object)new { e.Id, e.Kind, e.Message, e.Bar, e.At }), ct);

    public async Task<Guid> Create(Actor a, BotRequest r, CancellationToken ct)
    {
        var name = Name(r.Name, 50);
        Validate(r);
        if (r.StartingCash is < 100 or > 1_000_000 || decimal.Round(r.StartingCash, 2) != r.StartingCash) throw ApiError.Invalid("Starting cash must be between 100 and 1,000,000 with at most two decimals.");
        var (id, accountId) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        return await db.Tenant(a.OrgId, a.UserId, async c =>
        {
            await RequireVersion(c, r);
            if (await c.QuerySingleAsync<int>("SELECT count(*)::int FROM bots") >= MaxBots) throw new ApiError(409, "BOT_LIMIT", $"An organization can have up to {MaxBots} bots.");
            await TradingService.InsertAccount(c, a, accountId, $"Bot: {name}", r.StartingCash);
            await c.ExecuteAsync("""
                INSERT INTO bots (id, org_id, name, account_id, strategy_version_id, symbol, granularity, allocation_pct, created_by)
                VALUES (@id, @OrgId, @name, @accountId, @StrategyVersionId, @Symbol, @Granularity, @AllocationPct, @UserId)
                """, new { id, a.OrgId, name, accountId, r.StrategyVersionId, r.Symbol, r.Granularity, r.AllocationPct, a.UserId });
            await Event(c, a.OrgId, id, "Status", "Bot created.");
            await Db.Audit(c, a.OrgId, a.UserId, "bot.created", id.ToString(), new { name, r.StrategyVersionId, r.Symbol, r.Granularity, r.AllocationPct, r.StartingCash });
            return id;
        }, ct);
    }

    /// <summary>Settings change only while the bot is stopped and holds nothing, so one position never mixes two sets of rules.</summary>
    public Task Configure(Actor a, Guid botId, BotRequest r, CancellationToken ct)
    {
        var name = Name(r.Name, 50);
        Validate(r);
        return db.Tenant(a.OrgId, a.UserId, async c =>
        {
            var bot = await Locked(c, botId);
            if (bot.Status != "Stopped") throw new ApiError(409, "BOT_NOT_STOPPED", "Stop the bot before you change it.");
            if (await c.QuerySingleAsync<bool>("SELECT EXISTS (SELECT 1 FROM positions WHERE account_id = @AccountId AND quantity > 0)", bot))
                throw new ApiError(409, "BOT_HOLDS_POSITION", "Sell the bot's position in Paper trading before you change it.");
            await RequireVersion(c, r);
            await c.ExecuteAsync("""
                UPDATE bots SET name = @name, strategy_version_id = @StrategyVersionId, symbol = @Symbol, granularity = @Granularity, allocation_pct = @AllocationPct, config_version = config_version + 1, last_bar = NULL WHERE id = @botId
                """, new { botId, name, r.StrategyVersionId, r.Symbol, r.Granularity, r.AllocationPct });
            await Event(c, a.OrgId, botId, "Status", $"Settings changed to version {bot.ConfigVersion + 1}.");
            await Db.Audit(c, a.OrgId, a.UserId, "bot.configured", botId.ToString(), new { configVersion = bot.ConfigVersion + 1, r.StrategyVersionId, r.Symbol, r.Granularity, r.AllocationPct });
            return 0;
        }, ct);
    }

    public Task SetStatus(Actor a, Guid botId, string status, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var bot = await Locked(c, botId);
        if (bot.Status == status) return 0;
        if (status == "Paused" && bot.Status != "Running") throw new ApiError(409, "BOT_NOT_RUNNING", "Only a running bot can be paused.");
        if (status == "Running" && await c.QuerySingleAsync<bool>("SELECT kill_switch FROM risk_policies WHERE account_id = @AccountId", bot))
            throw new ApiError(409, "KILL_SWITCH", "The kill switch is on for this bot's account. Turn it off under Risk limits first.");
        var note = status == "Running" ? "Waiting for the first check." : "";
        // Starting after a stop looks at the newest bar at once. Resuming after a pause does not repeat a bar.
        await c.ExecuteAsync("""
            UPDATE bots SET status = @status, note = @note, problem_since = NULL, started_by = CASE WHEN @status = 'Running' THEN @UserId ELSE started_by END,
              last_heartbeat = CASE WHEN @status = 'Running' THEN now() ELSE last_heartbeat END, last_bar = CASE WHEN @reset THEN NULL ELSE last_bar END WHERE id = @botId
            """, new { botId, status, note, a.UserId, reset = status == "Running" && bot.Status == "Stopped" });
        var verb = (bot.Status, status) switch { ("Paused", "Running") => "resumed", (_, "Running") => "started", (_, "Paused") => "paused", _ => "stopped" };
        await Event(c, a.OrgId, botId, "Status", status == "Running" ? $"Bot {verb} with {bot.StrategyName} version {bot.StrategyVersion}." : $"Bot {verb}. Any position stays open.");
        await Db.Audit(c, a.OrgId, a.UserId, $"bot.{verb}", botId.ToString());
        return 0;
    }, ct);

    internal static async Task PauseForKillSwitch(NpgsqlConnection c, Guid orgId, Guid accountId)
    {
        const string reason = "Paused by the kill switch.";
        if (await c.QuerySingleOrDefaultAsync<Guid?>("UPDATE bots SET status = 'Paused', note = @reason, problem_since = NULL WHERE account_id = @accountId AND status = 'Running' RETURNING id", new { accountId, reason }) is not { } id) return;
        await Event(c, orgId, id, "Problem", reason);
        await AlertService.Raise(c, orgId, accountId, true, reason);
    }

    /// <summary>Always taken before the bot's own row, so two transactions cannot each wait for the other.</summary>
    internal static async Task LockAccount(NpgsqlConnection c, Guid botId) =>
        await TradingService.Lock(c, await c.QuerySingleOrDefaultAsync<Guid?>("SELECT account_id FROM bots WHERE id = @botId", new { botId }) ?? throw ApiError.NotFound("Bot"));

    /// <summary>Takes the account lock that orders also take, so a status change and an order can never overlap.</summary>
    internal static async Task<BotRow> Locked(NpgsqlConnection c, Guid botId)
    {
        await LockAccount(c, botId);
        return await c.QuerySingleAsync<BotRow>(Select + " WHERE b.id = @botId", new { botId });
    }

    internal static Task Event(NpgsqlConnection c, Guid orgId, Guid botId, string kind, string message, DateTimeOffset? bar = null) =>
        c.ExecuteAsync("INSERT INTO bot_events (org_id, bot_id, kind, message, bar) VALUES (@orgId, @botId, @kind, @message, @bar)", new { orgId, botId, kind, message, bar = bar?.UtcDateTime });

    static async Task RequireVersion(NpgsqlConnection c, BotRequest r)
    {
        var text = await c.QuerySingleOrDefaultAsync<string>("SELECT spec::text FROM strategy_versions WHERE id = @StrategyVersionId", new { r.StrategyVersionId }) ?? throw ApiError.NotFound("Strategy version");
        var spec = Json.Read<StrategySpec>(text);
        if (spec.Kind != StrategyKind.Model) return;
        var model = await ModelService.Usable(c, spec.ModelId) ?? throw NotApproved();
        if (model.Symbol != r.Symbol || model.Granularity != r.Granularity) throw ApiError.Invalid("A model works only on the market and timeframe it was trained on. Choose the same ones for the bot.");
    }
    static ApiError NotApproved() => new(409, "MODEL_NOT_APPROVED", "Only a model that passed every check, and is not retired, can drive a bot.");
    void Validate(BotRequest r)
    {
        if (r.Symbol is null || !options.Symbols.Contains(r.Symbol)) throw ApiError.Invalid("Unknown instrument.");
        if (!CandleStore.Granularities.Contains(r.Granularity)) throw ApiError.Invalid("Unsupported timeframe.");
        if (r.AllocationPct is < 1 or > 100) throw ApiError.Invalid("Cash to use must be between 1 and 100 percent.");
    }
    static StrategySpec Valid(StrategySpec? spec)
    {
        if (spec is null || !Enum.IsDefined(spec.Kind)) throw ApiError.Invalid("Choose a strategy type.");
        if (spec.Kind == StrategyKind.Model) throw ApiError.Invalid("Create a model strategy from the AI models page.");
        var errors = spec.Validate();
        return errors.Count == 0 ? spec : throw ApiError.Invalid(string.Join(" ", errors));
    }
    static string Name(string? value, int max)
    {
        var name = value?.Trim() ?? "";
        return name.Length >= 1 && name.Length <= max ? name : throw ApiError.Invalid($"Enter a name of up to {max} characters.");
    }
}

/// <summary>
/// Makes one decision per closed bar for each running bot. It can only submit orders through <see cref="TradingService.PlaceOrder"/>,
/// so the risk engine has the last word. State lives in the database, so a restart carries on where it left off.
/// </summary>
public sealed class BotRunner(Db db, TradingService trading, CandleStore candles, IMarketData market, TimeProvider clock, ILogger<BotRunner> log) : BackgroundService
{
    const int History = 500, MaxMissing = 25;
    static readonly TimeSpan BarWait = TimeSpan.FromMinutes(5), Silence = TimeSpan.FromMinutes(5), Stuck = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try { await RunOnce(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "Bot pass failed; it will retry"); }
        }
    }

    public async Task RunOnce(CancellationToken ct)
    {
        var refs = (await db.Shared(c => c.QueryAsync<(Guid OrgId, Guid BotId)>("SELECT org_id, bot_id FROM running_bot_refs()"), ct)).ToList();
        // One bot's failure is recorded on that bot and never stops the others.
        await Parallel.ForEachAsync(refs, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (x, token) =>
        {
            try { await Run(x.OrgId, x.BotId, token); }
            catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
            {
                if (e is not ApiError) log.LogError(e, "Bot {Bot} failed", x.BotId);
                try { await Problem(x.OrgId, x.BotId, e is ApiError known ? $"Will retry: {known.Message}" : "Will retry after an internal error.", token); }
                catch (Exception inner) when (inner is not OperationCanceledException) { log.LogError(inner, "Could not record a problem for bot {Bot}", x.BotId); }
            }
        });
    }

    async Task Run(Guid orgId, Guid botId, CancellationToken ct)
    {
        var silent = TimeSpan.Zero;
        var (bot, role, held, model) = await db.Tenant(orgId, null, async c =>
        {
            silent = TimeSpan.FromSeconds(await c.QuerySingleOrDefaultAsync<double?>("""
                UPDATE bots b SET last_heartbeat = now() FROM (SELECT id, last_heartbeat FROM bots WHERE id = @botId FOR UPDATE) o
                WHERE b.id = o.id AND b.status = 'Running' RETURNING extract(epoch FROM now() - o.last_heartbeat)::float8
                """, new { botId }) ?? 0);
            var b = await c.QuerySingleOrDefaultAsync<BotRow>(BotService.Select + " WHERE b.id = @botId AND b.status = 'Running'", new { botId });
            if (b is null) return (null, null, 0m, null);
            return ((BotRow?)b, await c.QuerySingleOrDefaultAsync<string>("SELECT role FROM memberships WHERE org_id = @orgId AND user_id = @StartedBy", new { orgId, b.StartedBy }),
                await c.QuerySingleOrDefaultAsync<decimal>("SELECT quantity FROM positions WHERE account_id = @AccountId AND symbol = @Symbol", b),
                Json.Read<StrategySpec>(b.Spec) is { Kind: StrategyKind.Model } s ? await ModelService.Usable(c, s.ModelId) : null);
        }, ct);
        if (bot is null) return;
        if (silent > Silence) await db.Tenant(orgId, null, async c =>
        {
            var gap = $"The server did not run this bot for {Span(silent)}. It now carries on from the newest bar.";
            await AlertService.Raise(c, orgId, bot.AccountId, false, gap);
            await BotService.Event(c, orgId, botId, "Problem", gap);
            return 0;
        }, ct);
        // A bot has exactly the rights of the person who started it, checked afresh each time.
        if (role is null || !Permissions.For(role).Contains(Permissions.Trade)) { await Pause(orgId, botId, "Paused because the person who started it can no longer trade.", ct); return; }

        var spec = Json.Read<StrategySpec>(bot.Spec);
        // Checked on every pass, so a retired model stops trading at once.
        if (spec.Kind == StrategyKind.Model && model is null) { await Pause(orgId, botId, "Paused because its AI model is no longer approved.", ct); return; }

        var bar = candles.LatestBar(bot.Granularity);
        if (bot.LastBar >= bar.UtcDateTime)
        {
            if (bot.ProblemSince is not null) await db.Tenant(orgId, null, c => c.ExecuteAsync("UPDATE bots SET problem_since = NULL WHERE id = @botId", new { botId }), ct);
            return;
        }
        var set = await candles.Get(bot.Symbol, bot.Granularity, History, ct);
        if (set.Candles.Count == 0 || set.Candles[^1].OpenTime != bar)
        {
            // The provider sends no bar when nothing traded. Wait a while, then skip it instead of deciding on old data.
            if (clock.GetUtcNow() - bar.AddSeconds(bot.Granularity) < BarWait) return;
            await Done(orgId, bot, bar, "The provider has no data for the latest bar, so it was skipped.", "Problem", ct, "no-bar");
            return;
        }
        if (set.Missing > MaxMissing) { await Done(orgId, bot, bar, $"{set.Missing} of {History} bars are missing, so no decision was made.", "Problem", ct, "gaps"); return; }

        bool? signal;
        var why = "";
        if (model is { Model: var m })
        {
            var chance = Features.Build(set.Candles)[^1] is { } x ? m.Probability(x) : (double?)null;
            signal = chance is null ? null : m.Hold(chance.Value, held > 0);
            why = FormattableString.Invariant($" Model's chance of a rise: {chance:P1}. It buys from {m.BuyAt:P0} and sells below {m.SellBelow:P0}.");
        }
        else signal = spec.Signals(set.Candles)[^1];
        if (signal is null) { await Done(orgId, bot, bar, "Not enough history for a decision.", "Problem", ct, "history"); return; }
        if (signal.Value == held > 0) { await Done(orgId, bot, bar, (held > 0 ? "Signal is to hold. Position kept." : "Signal is to stay out. Nothing to sell.") + why, null, ct); return; }

        var side = signal.Value ? Side.Buy : Side.Sell;
        // The ID is fixed by bot, bar and side, so a crash or restart cannot repeat the order.
        var clientOrderId = $"bot-{botId:N}-{bar.ToUnixTimeSeconds()}-{side}";
        var already = await db.Tenant(orgId, null, c => c.QuerySingleOrDefaultAsync<string>("SELECT status FROM orders WHERE account_id = @AccountId AND client_order_id = @clientOrderId", new { bot.AccountId, clientOrderId }), ct);
        if (already is not null) { await Done(orgId, bot, bar, $"Already ordered on this bar ({already.ToLowerInvariant()}).", null, ct); return; }

        var quote = await market.GetQuote(bot.Symbol, ct);
        var instrument = await market.GetInstrument(bot.Symbol, ct);
        var limits = await db.Tenant(orgId, null, c => c.QuerySingleAsync<(decimal Order, decimal Position, int Age)>(
            "SELECT max_order_notional, max_position_notional, max_quote_age_seconds FROM risk_policies WHERE account_id = @AccountId", bot), ct);
        if (!quote.IsWellFormed || quote.Age(DateTimeOffset.UtcNow) > TimeSpan.FromSeconds(limits.Age)) { await Problem(orgId, botId, "Will retry: waiting for a fresh price.", ct); return; }
        var quantity = held;
        if (side == Side.Buy)
        {
            // Size down to the account's limits, with a little room for the price to move before the risk check.
            var price = PaperBroker.MarketBuyPrice(quote, instrument, CostModel.Paper);
            var spend = Math.Min(bot.Cash * bot.AllocationPct / 100m / (1 + CostModel.Paper.FeeRate), Math.Min(limits.Order, limits.Position)) * 0.995m;
            quantity = Math.Floor(spend / price / instrument.QuantityIncrement) * instrument.QuantityIncrement;
            if (quantity <= 0) { await Done(orgId, bot, bar, "Not enough cash for the smallest order.", "Problem", ct, "cash"); return; }
        }
        OrderRow order;
        try { order = await trading.PlaceOrder(new(bot.StartedBy!.Value, orgId, role), bot.AccountId, new(clientOrderId, bot.Symbol, side, OrderType.Market, quantity, null), ct, botId); }
        catch (ApiError e) when (e.Code == "BOT_NOT_RUNNING") { return; } // paused while deciding
        var violations = Json.Read<RiskViolation[]>(order.Reasons);
        var reasons = string.Join(" ", violations.Select(v => v.Message));
        // A loss limit raises its own alert, so a refusal for that reason alone does not add another.
        var refusal = violations.All(v => v.Code is "MAX_DAILY_LOSS" or "MAX_DRAWDOWN") ? null : "refused";
        await Done(orgId, bot, bar, order.Status == "Filled"
            ? FormattableString.Invariant($"{(side == Side.Buy ? "Bought" : "Sold")} {quantity:0.########} {bot.Symbol} at {order.FillPrice:N2} (simulated).{why}")
            : $"{side} order refused by the risk engine. {reasons}{why}", order.Status == "Filled" ? "Order" : "Problem", ct, order.Status == "Filled" ? null : refusal);
    }

    static string Span(TimeSpan t) => t.TotalHours < 2 ? $"{t.TotalMinutes:0} minutes" : t.TotalDays < 2 ? $"{t.TotalHours:0} hours" : $"{t.TotalDays:0} days";

    /// <summary>
    /// Finishes a bar. Routine "no change" results only update the note, which keeps the log readable.
    /// With <paramref name="alert"/>, the note is also an alert, at most once per bot, cause and UTC day.
    /// </summary>
    Task Done(Guid orgId, BotRow bot, DateTimeOffset bar, string note, string? kind, CancellationToken ct, string? alert = null) => db.Tenant(orgId, null, async c =>
    {
        await BotService.LockAccount(c, bot.Id);
        await c.ExecuteAsync("UPDATE bots SET last_bar = @at, problem_since = NULL, note = CASE WHEN status = 'Running' THEN @note ELSE note END WHERE id = @Id", new { at = bar.UtcDateTime, note, bot.Id });
        if (kind is not null) await BotService.Event(c, orgId, bot.Id, kind, note, bar);
        if (alert is not null) await AlertService.Raise(c, orgId, bot.AccountId, false, note, FormattableString.Invariant($"bot:{bot.Id}:{alert}:{DateTime.UtcNow:yyyy-MM-dd}"));
        return 0;
    }, ct);

    /// <summary>Records a temporary problem once, not on every retry. It becomes an alert only if it lasts.</summary>
    Task Problem(Guid orgId, Guid botId, string note, CancellationToken ct) => db.Tenant(orgId, null, async c =>
    {
        await BotService.LockAccount(c, botId);
        var now = await c.QuerySingleOrDefaultAsync<(bool Changed, double Seconds, DateTime Since, Guid AccountId)?>("""
            UPDATE bots b SET note = @note, problem_since = coalesce(b.problem_since, now()) FROM (SELECT id, note FROM bots WHERE id = @botId FOR UPDATE) o
            WHERE b.id = o.id AND b.status = 'Running' RETURNING o.note <> @note, extract(epoch FROM now() - b.problem_since)::float8, b.problem_since, b.account_id
            """, new { botId, note });
        if (now is not { } p) return 0;
        if (p.Changed) await BotService.Event(c, orgId, botId, "Problem", note);
        if (TimeSpan.FromSeconds(p.Seconds) >= Stuck) await AlertService.Raise(c, orgId, p.AccountId, false, $"The bot has been unable to decide for over {Stuck.TotalMinutes:0} minutes. {note}", $"stuck:{botId}:{p.Since.Ticks}");
        return 0;
    }, ct);

    Task Pause(Guid orgId, Guid botId, string reason, CancellationToken ct) => db.Tenant(orgId, null, async c =>
    {
        await BotService.LockAccount(c, botId);
        if (await c.QuerySingleOrDefaultAsync<Guid?>("UPDATE bots SET status = 'Paused', note = @reason, problem_since = NULL WHERE id = @botId AND status = 'Running' RETURNING account_id", new { botId, reason }) is { } accountId)
        {
            await AlertService.Raise(c, orgId, accountId, true, reason);
            await BotService.Event(c, orgId, botId, "Problem", reason);
            await Db.Audit(c, orgId, null, "bot.paused_by_system", botId.ToString(), new { reason });
        }
        return 0;
    }, ct);
}
