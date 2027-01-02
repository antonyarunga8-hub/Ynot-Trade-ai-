using Dapper;
using Npgsql;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record CreateAccountRequest(string? Name, decimal StartingCash);
public sealed record OrderRequest(string? ClientOrderId, string? Symbol, Side Side, OrderType Type, decimal Quantity, decimal? LimitPrice, decimal? StopPrice = null);
public sealed record PolicyRequest(
    decimal MaxOrderNotional, decimal MaxPositionNotional, decimal MaxGrossExposure, decimal MaxDailyLoss, decimal MaxDrawdownPct,
    int MaxOpenPositions, int MaxOrdersPerMinute, int MaxQuoteAgeSeconds, int Version);

public sealed class OrderRow
{
    public Guid Id { get; init; }
    public Guid AccountId { get; init; }
    public string ClientOrderId { get; init; } = "";
    public string Symbol { get; init; } = "";
    public string Side { get; init; } = "";
    public string Type { get; init; } = "";
    public decimal Quantity { get; init; }
    public decimal? LimitPrice { get; init; }
    public decimal? StopPrice { get; init; }
    public string Status { get; init; } = "";
    public string Reasons { get; init; } = "[]";
    public decimal? FillPrice { get; init; }
    public decimal? Fee { get; init; }
    public decimal? RealizedPnl { get; init; }
    public DateTime CreatedAt { get; init; }
    public OrderIntent Intent => new(Symbol, Enum.Parse<Side>(Side), Enum.Parse<OrderType>(Type), Quantity, LimitPrice, StopPrice);
    public object View() => new { Id, AccountId, ClientOrderId, Symbol, Side, Type, Quantity, LimitPrice, StopPrice, Status, Reasons = Json.Read<RiskViolation[]>(Reasons), FillPrice, Fee, RealizedPnl, CreatedAt };
}

/// <summary>Paper trading only. No class in this application can send an order to a broker or exchange.</summary>
public sealed class TradingService(Db db, IMarketData market, MarketOptions options)
{
    static readonly CostModel Costs = CostModel.Paper;
    static readonly string[] WaitReasons = ["QUOTE_UNAVAILABLE", "QUOTE_STALE", "QUOTE_CLOCK_SKEW", "VALUATION_UNRELIABLE", "INSTRUMENT_DISABLED"];

    sealed class AccountRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public decimal StartingCash { get; init; }
        public decimal Cash { get; init; }
        public decimal PeakEquity { get; init; }
        public DateTime CreatedAt { get; init; }
    }
    sealed class PolicyRow
    {
        public decimal MaxOrderNotional { get; init; }
        public decimal MaxPositionNotional { get; init; }
        public decimal MaxGrossExposure { get; init; }
        public decimal MaxDailyLoss { get; init; }
        public decimal MaxDrawdownPct { get; init; }
        public int MaxOpenPositions { get; init; }
        public int MaxOrdersPerMinute { get; init; }
        public int MaxQuoteAgeSeconds { get; init; }
        public bool KillSwitch { get; init; }
        public int Version { get; init; }
        public DateTime UpdatedAt { get; init; }
        public RiskPolicy Policy => new(MaxOrderNotional, MaxPositionNotional, MaxGrossExposure, MaxDailyLoss, MaxDrawdownPct, MaxOpenPositions, MaxOrdersPerMinute, MaxQuoteAgeSeconds, KillSwitch);
    }
    sealed class PositionRow
    {
        public string Symbol { get; init; } = "";
        public decimal Quantity { get; init; }
        public decimal AverageCost { get; init; }
    }
    sealed record Valuation(AccountRow Account, PolicyRow Policy, List<PositionRow> Positions, decimal Equity, decimal Exposure, decimal Peak, decimal DayOpening, bool Reliable);

    const string OrderSelect = """
        SELECT o.id, o.account_id, o.client_order_id, o.symbol, o.side, o.type, o.quantity, o.limit_price, o.stop_price, o.status, o.reasons::text AS reasons,
               e.price AS fill_price, e.fee, e.realized_pnl, o.created_at
        FROM orders o LEFT JOIN executions e ON e.order_id = o.id
        """;

    public async Task<Guid> CreateAccount(Actor a, CreateAccountRequest r, CancellationToken ct)
    {
        var name = r.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 60) throw ApiError.Invalid("Enter an account name of up to 60 characters.");
        if (r.StartingCash is < 100 or > 1_000_000 || decimal.Round(r.StartingCash, 2) != r.StartingCash)
            throw ApiError.Invalid("Starting cash must be between 100 and 1,000,000 with at most two decimals.");
        var id = Guid.CreateVersion7();
        return await db.Tenant(a.OrgId, a.UserId, async c => { await InsertAccount(c, a, id, name, r.StartingCash); return id; }, ct);
    }

    internal static async Task InsertAccount(NpgsqlConnection c, Actor a, Guid id, string name, decimal startingCash)
    {
        var p = RiskPolicy.Default;
        await c.ExecuteAsync("INSERT INTO paper_accounts (id, org_id, name, starting_cash, cash, peak_equity) VALUES (@id, @OrgId, @name, @startingCash, @startingCash, @startingCash)",
            new { id, a.OrgId, name, startingCash });
        await c.ExecuteAsync("""
            INSERT INTO risk_policies (org_id, account_id, max_order_notional, max_position_notional, max_gross_exposure, max_daily_loss, max_drawdown_pct, max_open_positions, max_orders_per_minute, max_quote_age_seconds)
            VALUES (@OrgId, @id, @MaxOrderNotional, @MaxPositionNotional, @MaxGrossExposure, @MaxDailyLoss, @MaxDrawdownPct, @MaxOpenPositions, @MaxOrdersPerMinute, @MaxQuoteAgeSeconds)
            """, new { a.OrgId, id, p.MaxOrderNotional, p.MaxPositionNotional, p.MaxGrossExposure, p.MaxDailyLoss, p.MaxDrawdownPct, p.MaxOpenPositions, p.MaxOrdersPerMinute, p.MaxQuoteAgeSeconds });
        await Db.Audit(c, a.OrgId, a.UserId, "paper_account.created", id.ToString(), new { name, startingCash });
    }

    public Task<IEnumerable<object>> ListAccounts(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        (await c.QueryAsync<AccountRow>("SELECT * FROM paper_accounts ORDER BY created_at"))
        .Select(x => (object)new { x.Id, x.Name, x.StartingCash, Mode = "Paper" }), ct);

    public async Task<object> GetAccount(Actor a, Guid accountId, CancellationToken ct)
    {
        var quotes = await QuotesFor(a.OrgId, a.UserId, accountId, null, ct);
        return await db.Tenant(a.OrgId, a.UserId, async c =>
        {
            var v = await Value(c, a.OrgId, accountId, quotes, DateTimeOffset.UtcNow);
            return new
            {
                v.Account.Id, v.Account.Name, Mode = "Paper", Currency = "USD", v.Account.StartingCash, v.Account.Cash,
                // Without reliable prices these are unknown, so they are null instead of a guess.
                Equity = v.Reliable ? v.Equity : (decimal?)null,
                DayPnl = v.Reliable ? v.Equity - v.DayOpening : (decimal?)null,
                DrawdownPct = v.Reliable && v.Peak > 0 ? (v.Peak - v.Equity) / v.Peak * 100 : (decimal?)null,
                Exposure = v.Reliable ? v.Exposure : (decimal?)null,
                ValuationReliable = v.Reliable,
                Positions = v.Positions.Select(p =>
                {
                    var q = quotes.GetValueOrDefault(p.Symbol);
                    return new { p.Symbol, p.Quantity, p.AverageCost, Bid = q?.Bid, MarketValue = q?.Bid * p.Quantity, UnrealizedPnl = (q?.Bid - p.AverageCost) * p.Quantity, QuoteAsOf = q?.AsOf, QuoteSource = q?.Source, QuoteStatus = q?.Status };
                }),
                Risk = new { v.Policy.Policy, v.Policy.Version, v.Policy.UpdatedAt },
                Assumptions = new { Costs.FeeRate, Costs.SlippageRate },
            };
        }, ct);
    }

    /// <summary>The latest 100, plus every open order however old it is, so none can wait unseen.</summary>
    public Task<IEnumerable<object>> ListOrders(Actor a, Guid accountId, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        (await c.QueryAsync<OrderRow>(OrderSelect + """
             WHERE o.account_id = @accountId AND (o.status = 'Open' OR o.id IN (SELECT id FROM orders WHERE account_id = @accountId ORDER BY created_at DESC LIMIT 100))
            ORDER BY o.created_at DESC
            """, new { accountId })).Select(o => o.View()), ct);

    public async Task<OrderRow> PlaceOrder(Actor a, Guid accountId, OrderRequest r, CancellationToken ct, Guid? botId = null)
    {
        if (r.ClientOrderId is not { Length: >= 8 and <= 64 }) throw ApiError.Invalid("clientOrderId must be 8 to 64 characters.");
        if (r.Symbol is null || !options.Symbols.Contains(r.Symbol)) throw ApiError.Invalid("Unknown instrument.");
        if (!Enum.IsDefined(r.Side) || !Enum.IsDefined(r.Type)) throw ApiError.Invalid("Unknown side or order type.");
        if (Math.Abs(r.Quantity) > 1_000_000_000 || Math.Abs(r.LimitPrice ?? 0) > 1_000_000_000 || Math.Abs(r.StopPrice ?? 0) > 1_000_000_000) throw ApiError.Invalid("Quantity or price is too large.");
        var intent = new OrderIntent(r.Symbol, r.Side, r.Type, r.Quantity, r.Type == OrderType.Limit ? r.LimitPrice : null, r.Type == OrderType.Stop ? r.StopPrice : null);
        if (r.Type == OrderType.Stop && r.StopPrice is null) throw ApiError.Invalid("A stop order needs a stop price.");

        var instrument = await market.GetInstrument(r.Symbol, ct);
        var quotes = await QuotesFor(a.OrgId, a.UserId, accountId, r.Symbol, ct);
        return await db.Tenant(a.OrgId, a.UserId, async c =>
        {
            var now = DateTimeOffset.UtcNow;
            // Value() locks the account row, so orders on one account are checked strictly one after another.
            var v = await Value(c, a.OrgId, accountId, quotes, now);
            var existing = await c.QuerySingleOrDefaultAsync<OrderRow>(OrderSelect + " WHERE o.account_id = @accountId AND o.client_order_id = @ClientOrderId", new { accountId, r.ClientOrderId });
            if (existing is not null)
                return existing.Intent == intent ? existing : throw new ApiError(409, "DUPLICATE_ORDER_ID", "This order ID was already used for a different order.");

            // Checked under the account lock, which pausing also takes: once a bot is paused, none of its orders can follow.
            var owner = await c.QuerySingleOrDefaultAsync<(Guid Id, string Status)?>("SELECT id, status FROM bots WHERE account_id = @accountId", new { accountId });
            if (botId is null && owner?.Status == "Running") throw new ApiError(409, "BOT_RUNNING", "A running bot controls this account. Pause or stop the bot before you trade here.");
            if (botId is not null && (owner?.Id != botId || owner?.Status != "Running")) throw new ApiError(409, "BOT_NOT_RUNNING", "This bot is not running.");

            // After a stop sold, the bot would buy again on its next bar. An open stop would also block the bot's own sells.
            if (r.Type == OrderType.Stop && owner is not null) throw new ApiError(409, "BOT_ACCOUNT", "Stop orders are not available in a bot's account, because the bot decides when to sell. To get out now, pause the bot and sell.");

            var quote = quotes.GetValueOrDefault(r.Symbol);
            var decision = RiskEngine.Evaluate(intent, instrument, quote, v.Policy.Policy, await Context(c, v, r.Symbol, quotes, null), Costs, now);
            var fill = decision.Approved ? PaperBroker.TryFill(intent, quote!, instrument, Costs) : null;
            var status = !decision.Approved ? "Rejected" : fill is null ? "Open" : "Filled";
            var id = Guid.CreateVersion7();
            await c.ExecuteAsync("""
                INSERT INTO orders (id, org_id, account_id, client_order_id, symbol, side, type, quantity, limit_price, stop_price, status, reasons, quote_bid, quote_ask, quote_as_of, quote_source, created_by, bot_id)
                VALUES (@id, @OrgId, @accountId, @ClientOrderId, @Symbol, @side, @type, @Quantity, @LimitPrice, @StopPrice, @status, @reasons::jsonb, @Bid, @Ask, @AsOf, @Source, @UserId, @botId)
                """, new
            {
                id, a.OrgId, accountId, r.ClientOrderId, r.Symbol, side = r.Side.ToString(), type = r.Type.ToString(), r.Quantity, intent.LimitPrice, intent.StopPrice, status,
                reasons = Json.Write(decision.Violations), quote?.Bid, quote?.Ask, AsOf = quote?.AsOf.UtcDateTime, quote?.Source, a.UserId, botId,
            });
            if (fill is not null) await Execute(c, a.OrgId, v, id, intent, fill, quote!);
            await Db.Audit(c, a.OrgId, a.UserId, $"order.{status.ToLowerInvariant()}", id.ToString(),
                new { botId, intent.Symbol, intent.Side, intent.Type, intent.Quantity, intent.LimitPrice, intent.StopPrice, policyVersion = v.Policy.Version, reasons = decision.Violations.Select(x => x.Code) });
            return await c.QuerySingleAsync<OrderRow>(OrderSelect + " WHERE o.id = @id", new { id });
        }, ct);
    }

    public Task CancelOrder(Actor a, Guid accountId, Guid orderId, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        await LockAccount(c, accountId);
        var changed = await c.ExecuteAsync("UPDATE orders SET status = 'Cancelled', updated_at = now() WHERE id = @orderId AND account_id = @accountId AND status = 'Open'", new { orderId, accountId });
        if (changed == 0) throw new ApiError(409, "NOT_OPEN", "Only an open order can be cancelled.");
        await Db.Audit(c, a.OrgId, a.UserId, "order.cancelled", orderId.ToString());
        return 0;
    }, ct);

    public Task UpdatePolicy(Actor a, Guid accountId, PolicyRequest r, CancellationToken ct)
    {
        var policy = new RiskPolicy(r.MaxOrderNotional, r.MaxPositionNotional, r.MaxGrossExposure, r.MaxDailyLoss, r.MaxDrawdownPct, r.MaxOpenPositions, r.MaxOrdersPerMinute, r.MaxQuoteAgeSeconds, false);
        var errors = policy.Validate();
        if (errors.Count > 0) throw ApiError.Invalid(string.Join(" ", errors));
        return db.Tenant(a.OrgId, a.UserId, async c =>
        {
            await LockAccount(c, accountId);
            var before = await c.QuerySingleAsync<PolicyRow>("SELECT * FROM risk_policies WHERE account_id = @accountId", new { accountId });
            if (before.Version != r.Version) throw new ApiError(409, "POLICY_CHANGED", "Someone else changed these limits. Reload and try again.");
            await c.ExecuteAsync("""
                UPDATE risk_policies SET max_order_notional = @MaxOrderNotional, max_position_notional = @MaxPositionNotional, max_gross_exposure = @MaxGrossExposure,
                  max_daily_loss = @MaxDailyLoss, max_drawdown_pct = @MaxDrawdownPct, max_open_positions = @MaxOpenPositions, max_orders_per_minute = @MaxOrdersPerMinute,
                  max_quote_age_seconds = @MaxQuoteAgeSeconds, version = version + 1, updated_at = now() WHERE account_id = @accountId
                """, new { accountId, r.MaxOrderNotional, r.MaxPositionNotional, r.MaxGrossExposure, r.MaxDailyLoss, r.MaxDrawdownPct, r.MaxOpenPositions, r.MaxOrdersPerMinute, r.MaxQuoteAgeSeconds });
            await Db.Audit(c, a.OrgId, a.UserId, "risk_policy.updated", accountId.ToString(), new { before = before.Policy, after = policy with { KillSwitch = before.KillSwitch } });
            return 0;
        }, ct);
    }

    /// <summary>Anyone who can trade may stop trading. Only a risk manager may allow it again.</summary>
    public Task SetKillSwitch(Actor a, Guid accountId, bool on, CancellationToken ct)
    {
        if (!on && !Permissions.For(a.Role).Contains(Permissions.ManageRisk))
            throw new ApiError(403, "NOT_PERMITTED", "Only an owner or administrator can turn the kill switch off.");
        return db.Tenant(a.OrgId, a.UserId, async c =>
        {
            await LockAccount(c, accountId);
            await c.ExecuteAsync("UPDATE risk_policies SET kill_switch = @on, version = version + 1, updated_at = now() WHERE account_id = @accountId", new { on, accountId });
            var cancelled = on ? await c.ExecuteAsync("UPDATE orders SET status = 'Cancelled', updated_at = now(), reasons = @reasons::jsonb WHERE account_id = @accountId AND status = 'Open'",
                new { accountId, reasons = Json.Write(new[] { new RiskViolation("KILL_SWITCH", "Cancelled by the emergency kill switch.") }) }) : 0;
            if (on) await BotService.PauseForKillSwitch(c, a.OrgId, accountId);
            await Db.Audit(c, a.OrgId, a.UserId, on ? "kill_switch.on" : "kill_switch.off", accountId.ToString(), new { cancelled });
            return 0;
        }, ct);
    }

    /// <summary>Called by the background monitor. Every resting order passes the full risk check again before it fills.</summary>
    public async Task TryFillOpenOrder(Guid orgId, Guid orderId, CancellationToken ct)
    {
        var order = await db.Tenant(orgId, null, c => c.QuerySingleOrDefaultAsync<OrderRow>(OrderSelect + " WHERE o.id = @orderId AND o.status = 'Open'", new { orderId }), ct);
        if (order is null) return;
        var instrument = await market.GetInstrument(order.Symbol, ct);
        var quotes = await QuotesFor(orgId, null, order.AccountId, order.Symbol, ct);
        if (!quotes.TryGetValue(order.Symbol, out var quote) || !quote.IsWellFormed || PaperBroker.TryFill(order.Intent, quote, instrument, Costs) is not { } fill) return;
        await db.Tenant(orgId, null, async c =>
        {
            var now = DateTimeOffset.UtcNow;
            var v = await Value(c, orgId, order.AccountId, quotes, now);
            if (await c.QuerySingleAsync<string>("SELECT status FROM orders WHERE id = @orderId", new { orderId }) != "Open") return 0;
            var decision = RiskEngine.Evaluate(order.Intent.Triggered, instrument, quote, v.Policy.Policy, await Context(c, v, order.Symbol, quotes, orderId), Costs, now);
            if (decision.Approved)
            {
                await Execute(c, orgId, v, orderId, order.Intent, fill, quote);
                await c.ExecuteAsync("UPDATE orders SET status = 'Filled', updated_at = now(), quote_bid = @Bid, quote_ask = @Ask, quote_as_of = @asOf, quote_source = @Source WHERE id = @orderId",
                    new { orderId, quote.Bid, quote.Ask, asOf = quote.AsOf.UtcDateTime, quote.Source });
                await Db.Audit(c, orgId, null, "order.filled", orderId.ToString(), new { fill.Price, fill.Quantity });
                if (order.StopPrice is { } stop)
                    await AlertService.Raise(c, orgId, order.AccountId, false, FormattableString.Invariant($"A stop order sold {fill.Quantity:0.########} {order.Symbol} at {fill.Price:N2}. The stop price was {stop:N2}."));
            }
            // Unreliable data is temporary, so the order keeps waiting. A broken limit cancels it.
            else if (decision.Violations.All(x => !WaitReasons.Contains(x.Code)))
            {
                await c.ExecuteAsync("UPDATE orders SET status = 'Cancelled', updated_at = now(), reasons = @reasons::jsonb WHERE id = @orderId", new { orderId, reasons = Json.Write(decision.Violations) });
                await Db.Audit(c, orgId, null, "order.cancelled_by_risk", orderId.ToString(), new { reasons = decision.Violations.Select(x => x.Code) });
                if (order.StopPrice is not null)
                    await AlertService.Raise(c, orgId, order.AccountId, true, $"A stop order for {order.Symbol} could not sell and was cancelled. {string.Join(" ", decision.Violations.Select(x => x.Message))}");
            }
            return 0;
        }, ct);
    }

    public async Task Revalue(Guid orgId, Guid accountId, CancellationToken ct)
    {
        var quotes = await QuotesFor(orgId, null, accountId, null, ct);
        await db.Tenant(orgId, null, c => Value(c, orgId, accountId, quotes, DateTimeOffset.UtcNow), ct);
    }

    async Task<Dictionary<string, Quote>> QuotesFor(Guid orgId, Guid? userId, Guid accountId, string? extra, CancellationToken ct)
    {
        var symbols = (await db.Tenant(orgId, userId, c => c.QueryAsync<string>("SELECT symbol FROM positions WHERE account_id = @accountId AND quantity > 0", new { accountId }), ct)).ToHashSet();
        if (extra is not null) symbols.Add(extra);
        var result = new Dictionary<string, Quote>();
        foreach (var (symbol, task) in symbols.Select(s => (s, market.GetQuote(s, ct))).ToList())
        {
            // A missing quote stays missing. The risk engine rejects on it, and valuation is marked unreliable.
            try { result[symbol] = await task; } catch (ApiError) { }
        }
        return result;
    }

    internal static Task Lock(NpgsqlConnection c, Guid accountId) => LockAccount(c, accountId);

    static async Task<AccountRow> LockAccount(NpgsqlConnection c, Guid accountId) =>
        await c.QuerySingleOrDefaultAsync<AccountRow>("SELECT * FROM paper_accounts WHERE id = @accountId FOR UPDATE", new { accountId }) ?? throw ApiError.NotFound("Paper account");

    static async Task<Valuation> Value(NpgsqlConnection c, Guid orgId, Guid accountId, Dictionary<string, Quote> quotes, DateTimeOffset now)
    {
        var account = await LockAccount(c, accountId);
        var policy = await c.QuerySingleAsync<PolicyRow>("SELECT * FROM risk_policies WHERE account_id = @accountId", new { accountId });
        var positions = (await c.QueryAsync<PositionRow>("SELECT symbol, quantity, average_cost FROM positions WHERE account_id = @accountId AND quantity > 0 ORDER BY symbol", new { accountId })).ToList();
        var maxAge = TimeSpan.FromSeconds(policy.MaxQuoteAgeSeconds);
        var reliable = positions.All(p => quotes.TryGetValue(p.Symbol, out var q) && q.IsWellFormed && q.Age(now) <= maxAge);
        var exposure = positions.Sum(p => quotes.TryGetValue(p.Symbol, out var q) ? q.Bid * p.Quantity : p.AverageCost * p.Quantity);
        var equity = account.Cash + exposure;
        if (!reliable) return new(account, policy, positions, equity, exposure, account.PeakEquity, equity, false);

        var peak = Math.Max(account.PeakEquity, equity);
        if (peak > account.PeakEquity) await c.ExecuteAsync("UPDATE paper_accounts SET peak_equity = @peak WHERE id = @accountId", new { peak, accountId });
        var day = now.UtcDateTime.ToString("yyyy-MM-dd"); // text, so the database time zone cannot shift it
        await c.ExecuteAsync("INSERT INTO account_days (org_id, account_id, day, opening_equity) VALUES (@orgId, @accountId, @day::date, @equity) ON CONFLICT DO NOTHING", new { orgId, accountId, day, equity });
        var opening = await c.QuerySingleAsync<decimal>("SELECT opening_equity FROM account_days WHERE account_id = @accountId AND day = @day::date", new { accountId, day });
        await AlertService.CheckLimits(c, orgId, accountId, policy.Policy, equity, peak, opening, day);
        return new(account, policy, positions, equity, exposure, peak, opening, true);
    }

    static async Task<RiskContext> Context(NpgsqlConnection c, Valuation v, string symbol, Dictionary<string, Quote> quotes, Guid? excludeOrder)
    {
        var open = (await c.QueryAsync<OrderRow>(OrderSelect + " WHERE o.account_id = @Id AND o.status = 'Open'", new { v.Account.Id })).Where(o => o.Id != excludeOrder).Select(o => o.Intent).ToList();
        // The frequency limit applies to submissions, so it does not apply again when a resting order fills.
        var recent = excludeOrder is null ? await c.QuerySingleAsync<int>("SELECT count(*)::int FROM orders WHERE account_id = @Id AND created_at > now() - interval '1 minute'", new { v.Account.Id }) : 0;
        var held = v.Positions.FirstOrDefault(p => p.Symbol == symbol);
        var buys = open.Where(o => o.Side == Side.Buy).ToList();
        var newSymbolsPending = buys.Select(o => o.Symbol).Distinct().Count(s => s != symbol && v.Positions.All(p => p.Symbol != s));
        return new(v.Account.Cash, v.Equity, v.Peak, v.DayOpening, held?.Quantity ?? 0,
            open.Where(o => o.Side == Side.Sell && o.Symbol == symbol).Sum(o => o.Quantity),
            held is null ? 0 : held.Quantity * (quotes.GetValueOrDefault(symbol)?.Bid ?? held.AverageCost),
            v.Exposure, buys.Sum(o => o.Quantity * o.LimitPrice!.Value), buys.Where(o => o.Symbol == symbol).Sum(o => o.Quantity * o.LimitPrice!.Value),
            v.Positions.Count + newSymbolsPending, recent, v.Reliable);
    }

    static async Task Execute(NpgsqlConnection c, Guid orgId, Valuation v, Guid orderId, OrderIntent intent, Fill fill, Quote quote)
    {
        var held = v.Positions.FirstOrDefault(p => p.Symbol == intent.Symbol);
        var (position, cashDelta, pnl) = PaperBroker.Apply(new(held?.Quantity ?? 0, held?.AverageCost ?? 0), intent.Side, fill);
        var accountId = v.Account.Id;
        await c.ExecuteAsync("""
            INSERT INTO executions (id, org_id, order_id, account_id, symbol, side, quantity, price, fee, realized_pnl, quote_source, quote_as_of)
            VALUES (@id, @orgId, @orderId, @accountId, @Symbol, @side, @Quantity, @Price, @Fee, @pnl, @Source, @asOf)
            """, new { id = Guid.CreateVersion7(), orgId, orderId, accountId, intent.Symbol, side = intent.Side.ToString(), fill.Quantity, fill.Price, fill.Fee, pnl, quote.Source, asOf = quote.AsOf.UtcDateTime });
        await c.ExecuteAsync("""
            INSERT INTO positions (org_id, account_id, symbol, quantity, average_cost) VALUES (@orgId, @accountId, @Symbol, @Quantity, @AverageCost)
            ON CONFLICT (account_id, symbol) DO UPDATE SET quantity = excluded.quantity, average_cost = excluded.average_cost
            """, new { orgId, accountId, intent.Symbol, position.Quantity, position.AverageCost });
        await c.ExecuteAsync("UPDATE paper_accounts SET cash = cash + @cashDelta WHERE id = @accountId", new { cashDelta, accountId });
    }
}

/// <summary>Runs on the server, so resting orders and loss tracking never depend on an open browser.</summary>
public sealed class PaperMonitor(Db db, TradingService trading, ILogger<PaperMonitor> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        for (var tick = 0; await timer.WaitForNextTickAsync(ct); tick++)
        {
            try { await RunOnce(tick % 6 == 0, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "Paper monitor pass failed; it will retry"); }
        }
    }

    public async Task RunOnce(bool revalue, CancellationToken ct)
    {
        foreach (var (orgId, orderId) in (await db.Shared(c => c.QueryAsync<(Guid, Guid)>("SELECT org_id, order_id FROM open_order_refs()"), ct)).ToList())
            await Guard(() => trading.TryFillOpenOrder(orgId, orderId, ct), "order", orderId);
        if (!revalue) return;
        foreach (var (orgId, accountId) in (await db.Shared(c => c.QueryAsync<(Guid, Guid)>("SELECT org_id, account_id FROM accounts_to_value()"), ct)).ToList())
            await Guard(() => trading.Revalue(orgId, accountId, ct), "account", accountId);
    }

    async Task Guard(Func<Task> work, string kind, Guid id)
    {
        try { await work(); }
        catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning("Monitor skipped {Kind} {Id}: {Error}", kind, id, e.Message); }
    }
}
