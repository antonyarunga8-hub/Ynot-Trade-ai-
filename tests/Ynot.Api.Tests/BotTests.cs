using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ynot.Api;

/// <summary>Stored candles are shared, so each test that needs its own price path uses its own symbol and timeframe.</summary>
[Collection("api")]
public class BotTests(ApiFixture f) : IDisposable
{
    readonly BotRunner runner = f.Services.GetRequiredService<BotRunner>();
    public void Dispose()
    {
        f.Clock.Offset = TimeSpan.Zero; f.Market.Path.Clear(); f.Market.Down = false; f.Market.Age = TimeSpan.Zero; f.Market.Gap = _ => false;
        using var c = new NpgsqlConnection(f.Admin); // leave no bot running for the next test
        c.Execute("UPDATE bots SET status = 'Stopped'");
    }

    static readonly object Sma = new { kind = "SmaCross", fast = 5, slow = 20 };
    static decimal Rising(DateTimeOffset t) => 1000 + (decimal)(t - DateTimeOffset.UnixEpoch).TotalDays / 100;
    Task Tick() => runner.RunOnce(TestContext.Current.CancellationToken);

    static async Task<string> Version(User u)
    {
        await u.Post("/api/strategies", new { name = "S" + Guid.NewGuid().ToString("N")[..8], spec = Sma });
        return (await u.Get("/api/strategies"))[0].GetProperty("versions")[0].S("id");
    }
    static object Request(string version, string symbol, int granularity, decimal cash = 1_000) => new { name = "Bot", strategyVersionId = version, symbol, granularity, startingCash = cash, allocationPct = 95 };
    async Task<(string Id, string Account)> Bot(User u, string symbol, int granularity, decimal cash = 1_000, bool start = true)
    {
        var id = (await u.Post("/api/bots", Request(await Version(u), symbol, granularity, cash))).S("id");
        if (start) await u.Post($"/api/bots/{id}/start", new { });
        return (id, (await u.Get("/api/bots"))[0].S("accountId"));
    }
    static async Task<JsonElement[]> Orders(User u, string account) => (await u.Get($"/api/paper/accounts/{account}/orders")).EnumerateArray().ToArray();

    [Fact] public async Task Buys_on_the_signal_once_then_sells_when_it_ends()
    {
        var u = await f.NewOrg();
        var crash = DateTimeOffset.MaxValue;
        f.Market.Path["BTC-USD"] = t => t >= crash ? 10 : Rising(t);
        var (id, account) = await Bot(u, "BTC-USD", 900);
        await Tick(); await Tick(); await Tick();
        var order = Assert.Single(await Orders(u, account));
        Assert.Equal(("Buy", "Filled"), (order.S("side"), order.S("status")));
        Assert.InRange(order.D("quantity") * order.D("fillPrice"), 900, 950);

        crash = f.Services.GetRequiredService<CandleStore>().LatestBar(900).AddSeconds(900);
        f.Clock.Offset = TimeSpan.FromSeconds(900);
        await Tick(); await Tick();
        var orders = await Orders(u, account);
        Assert.Equal(2, orders.Length);
        Assert.Equal(("Sell", "Filled"), (orders[0].S("side"), orders[0].S("status")));
        var bot = (await u.Get("/api/bots"))[0];
        Assert.Equal(1, bot.GetProperty("closedTrades").GetInt32());
        Assert.Equal(bot.D("realizedPnl"), (await u.Get($"/api/paper/accounts/{account}")).D("cash") - 1_000, 8);
        Assert.Contains("Bought", (await u.Get($"/api/bots/{id}/events")).ToString());
    }

    [Fact] public async Task Restart_cannot_repeat_an_order_for_the_same_bar()
    {
        var u = await f.NewOrg(); f.Market.Path["BTC-USD"] = Rising;
        var (_, account) = await Bot(u, "BTC-USD", 21600);
        await Tick();
        // Simulates a crash after the order but before progress was saved, with the position already gone.
        await using (var c = new NpgsqlConnection(f.Admin)) await c.ExecuteAsync("UPDATE bots SET last_bar = NULL WHERE account_id = @a; UPDATE positions SET quantity = 0 WHERE account_id = @a", new { a = Guid.Parse(account) });
        await Tick();
        Assert.Single(await Orders(u, account));
    }

    [Fact] public async Task Risk_engine_overrules_the_bot()
    {
        var u = await f.NewOrg(); f.Market.Path["BTC-USD"] = Rising;
        var (id, account) = await Bot(u, "BTC-USD", 86400);
        await using (var c = new NpgsqlConnection(f.Admin)) await c.ExecuteAsync("UPDATE paper_accounts SET peak_equity = 5000 WHERE id = @a", new { a = Guid.Parse(account) });
        await Tick();
        var order = Assert.Single(await Orders(u, account));
        Assert.Equal("Rejected", order.S("status")); Assert.Contains("MAX_DRAWDOWN", order.Codes());
        Assert.Contains("refused by the risk engine", (await u.Get($"/api/bots/{id}/events")).ToString());
    }

    [Fact] public async Task Large_bot_sizes_down_to_the_account_limits()
    {
        var u = await f.NewOrg(); f.Market.Path["ETH-USD"] = Rising;
        var (_, account) = await Bot(u, "ETH-USD", 900, cash: 500_000);
        await Tick();
        var order = Assert.Single(await Orders(u, account));
        Assert.Equal("Filled", order.S("status"));
        Assert.InRange(order.D("quantity") * order.D("fillPrice"), 9_900, 10_000);
    }

    [Fact] public async Task Paused_and_stopped_bots_do_nothing()
    {
        var u = await f.NewOrg(); f.Market.Path["ETH-USD"] = Rising;
        var (id, account) = await Bot(u, "ETH-USD", 3600);
        await u.Post($"/api/bots/{id}/pause", new { }); await Tick();
        Assert.Empty(await Orders(u, account));
        await u.Post($"/api/bots/{id}/stop", new { }); await Tick();
        Assert.Empty(await Orders(u, account));
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/bots/{id}/pause", new { }), "BOT_NOT_RUNNING");
        await u.Post($"/api/bots/{id}/start", new { }); await Tick();
        Assert.Single(await Orders(u, account));
    }

    [Fact] public async Task An_order_decided_before_a_pause_cannot_land_after_it()
    {
        var u = await f.NewOrg();
        var (id, account) = await Bot(u, "BTC-USD", 3600);
        await u.Post($"/api/bots/{id}/pause", new { });
        await using var c = new NpgsqlConnection(f.Admin);
        var (user, org) = await c.QuerySingleAsync<(Guid, Guid)>("SELECT started_by, org_id FROM bots WHERE id = @id", new { id = Guid.Parse(id) });
        var error = await Assert.ThrowsAsync<ApiError>(() => f.Services.GetRequiredService<TradingService>().PlaceOrder(
            new(user, org, "owner"), Guid.Parse(account), new("late-order", "BTC-USD", Ynot.Domain.Side.Buy, Ynot.Domain.OrderType.Market, 1, null), TestContext.Current.CancellationToken, Guid.Parse(id)));
        Assert.Equal("BOT_NOT_RUNNING", error.Code);
        Assert.Empty(await Orders(u, account));
    }

    [Fact] public async Task Kill_switch_pauses_the_bot_and_it_does_not_restart_itself()
    {
        var u = await f.NewOrg(); f.Market.Path["ETH-USD"] = Rising;
        var (id, account) = await Bot(u, "ETH-USD", 21600);
        await u.Put($"/api/paper/accounts/{account}/kill-switch", new { on = true });
        Assert.Equal("Paused", (await u.Get("/api/bots"))[0].S("status"));
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/bots/{id}/start", new { }), "KILL_SWITCH");
        await u.Put($"/api/paper/accounts/{account}/kill-switch", new { on = false });
        await Tick();
        Assert.Equal("Paused", (await u.Get("/api/bots"))[0].S("status"));
        Assert.Empty(await Orders(u, account));
    }

    [Fact] public async Task Outage_or_stale_price_delays_the_bar_and_is_logged_once()
    {
        var u = await f.NewOrg(); f.Market.Path["ETH-USD"] = Rising;
        var (id, account) = await Bot(u, "ETH-USD", 86400);
        f.Market.Down = true; await Tick(); await Tick(); await Tick();
        Assert.Empty(await Orders(u, account));
        Assert.Single((await u.Get($"/api/bots/{id}/events")).EnumerateArray(), e => e.S("kind") == "Problem");
        f.Market.Down = false; f.Market.Age = TimeSpan.FromMinutes(5); await Tick();
        Assert.Empty(await Orders(u, account));
        f.Market.Age = TimeSpan.Zero; await Tick();
        Assert.Equal("Filled", Assert.Single(await Orders(u, account)).S("status"));
    }

    [Fact] public async Task Poor_history_means_no_decision()
    {
        var u = await f.NewOrg(); f.Market.Path["SOL-USD"] = Rising;
        // Counted back from now, so the newest bar is always there whatever the time of day.
        int Ago(DateTimeOffset t) => (DateTimeOffset.UtcNow.Hour - t.Hour + 24) % 24;
        f.Market.Gap = t => Ago(t) == 6;
        var (id, account) = await Bot(u, "SOL-USD", 900);
        await Tick();
        // 500 quarter-hour bars with one hour a day missing lack about 20, which is allowed. A wider gap is not.
        f.Market.Path["SOL-USD"] = Rising; f.Market.Gap = t => Ago(t) is 6 or 7 or 8;
        var (wide, wideAccount) = await Bot(u, "SOL-USD", 300);
        await Tick();
        var missing = (await u.Get($"/api/bots/{wide}/events")).ToString();
        Assert.Contains("bars are missing", missing);
        Assert.Empty(await Orders(u, wideAccount));
        Assert.DoesNotContain("bars are missing", (await u.Get($"/api/bots/{id}/events")).ToString());
    }

    [Fact] public async Task Bot_stops_trading_when_its_starter_loses_the_right_to()
    {
        var owner = await f.NewOrg(); var trader = await f.Join(owner, "trader"); f.Market.Path["SOL-USD"] = Rising;
        var (_, account) = await Bot(trader, "SOL-USD", 21600);
        await using (var c = new NpgsqlConnection(f.Admin)) await c.ExecuteAsync("UPDATE memberships SET role = 'viewer' WHERE user_id = (SELECT id FROM users WHERE email = @Email)", new { trader.Email });
        await Tick();
        Assert.Equal("Paused", (await owner.Get("/api/bots"))[0].S("status"));
        Assert.Empty(await Orders(owner, account));
    }

    [Fact] public async Task Several_bots_run_independently_and_one_failure_does_not_stop_the_rest()
    {
        var u = await f.NewOrg(); f.Market.Path["SOL-USD"] = Rising;
        var (broken, brokenAccount) = await Bot(u, "SOL-USD", 86400);
        var (_, a) = await Bot(u, "SOL-USD", 86400); var (_, b) = await Bot(u, "SOL-USD", 86400);
        await using (var c = new NpgsqlConnection(f.Admin)) await c.ExecuteAsync("DELETE FROM risk_policies WHERE account_id = @x", new { x = Guid.Parse(brokenAccount) });
        await Tick();
        Assert.Empty(await Orders(u, brokenAccount));
        Assert.Contains("Will retry", (await u.Get($"/api/bots/{broken}/events")).ToString());
        foreach (var account in new[] { a, b }) Assert.Equal("Filled", Assert.Single(await Orders(u, account)).S("status"));
    }

    [Fact] public async Task Manual_orders_and_settings_are_guarded_by_bot_state()
    {
        var u = await f.NewOrg(); f.Market.Path["ETH-USD"] = Rising;
        var (id, account) = await Bot(u, "ETH-USD", 3600);
        await Tick();
        var sell = new { clientOrderId = Guid.NewGuid().ToString(), symbol = "ETH-USD", side = "Sell", type = "Market", quantity = (await Orders(u, account))[0].D("quantity") };
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/paper/accounts/{account}/orders", sell), "BOT_RUNNING");
        var change = Request((await u.Get("/api/bots"))[0].S("strategyVersionId"), "BTC-USD", 3600);
        await u.Fails(409, u.Http.PutAsJsonAsync($"/api/bots/{id}", change), "BOT_NOT_STOPPED");
        await u.Post($"/api/bots/{id}/stop", new { });
        await u.Fails(409, u.Http.PutAsJsonAsync($"/api/bots/{id}", change), "BOT_HOLDS_POSITION");
        await u.Post($"/api/paper/accounts/{account}/orders", sell);
        await u.Put($"/api/bots/{id}", change);
        Assert.Equal(2, (await u.Get("/api/bots"))[0].GetProperty("configVersion").GetInt32());
    }

    [Fact] public async Task Strategy_versions_are_kept_and_validated()
    {
        var u = await f.NewOrg();
        var id = (await u.Post("/api/strategies", new { name = "Trend", spec = Sma })).S("id");
        await u.Post($"/api/strategies/{id}/versions", new { spec = new { kind = "SmaCross", fast = 10, slow = 30 } });
        var versions = (await u.Get("/api/strategies"))[0].GetProperty("versions");
        Assert.Equal([2, 1], versions.EnumerateArray().Select(v => v.GetProperty("version").GetInt32()));
        Assert.Equal(5, versions[1].GetProperty("spec").GetProperty("fast").GetInt32());
        await u.Fails(409, u.Http.PostAsJsonAsync("/api/strategies", new { name = "Trend", spec = Sma }), "NAME_IN_USE");
        await u.Fails(400, u.Http.PostAsJsonAsync($"/api/strategies/{id}/versions", new { spec = new { kind = "SmaCross", fast = 50, slow = 20 } }));
        await using var c = new NpgsqlConnection(f.App);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE strategy_versions SET version = 9"))).SqlState);
    }

    [Fact] public async Task Tenants_and_roles_are_separated()
    {
        var a = await f.NewOrg(); var b = await f.NewOrg(); var analyst = await f.Join(a, "analyst"); var viewer = await f.Join(a, "viewer");
        var (id, _) = await Bot(a, "BTC-USD", 3600, start: false);
        var version = (await a.Get("/api/bots"))[0].S("strategyVersionId");
        Assert.Equal(0, (await b.Get("/api/bots")).GetArrayLength());
        Assert.Equal(0, (await b.Get("/api/strategies")).GetArrayLength());
        Assert.Equal(0, (await b.Get($"/api/bots/{id}/events")).GetArrayLength());
        await b.Fails(404, b.Http.PostAsJsonAsync($"/api/bots/{id}/start", new { }));
        await b.Fails(404, b.Http.PostAsJsonAsync("/api/bots", Request(version, "BTC-USD", 3600)));
        foreach (var u in new[] { analyst, viewer }) await u.Fails(403, u.Http.PostAsJsonAsync($"/api/bots/{id}/start", new { }), "NOT_PERMITTED");
        await viewer.Fails(403, viewer.Http.PostAsJsonAsync("/api/strategies", new { name = "x", spec = Sma }));
        await analyst.Post("/api/strategies", new { name = "Analyst's", spec = Sma });
    }
}
