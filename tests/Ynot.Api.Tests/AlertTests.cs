using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ynot.Api;

[Collection("api")]
public class AlertTests(ApiFixture f) : IDisposable
{
    public void Dispose()
    {
        f.Clock.Offset = TimeSpan.Zero; f.Market.Path.Clear(); f.Market.Down = false; f.Market.Ask["ETH-USD"] = 10m;
        Sql("UPDATE bots SET status = 'Stopped'; UPDATE positions SET quantity = 0");
    }
    void Sql(string sql, object? x = null) { using var c = new NpgsqlConnection(f.Admin); c.Execute(sql, x); }
    Task Tick() => f.Services.GetRequiredService<BotRunner>().RunOnce(TestContext.Current.CancellationToken);
    Task Watch() => f.Services.GetRequiredService<PaperMonitor>().RunOnce(true, TestContext.Current.CancellationToken);
    static decimal Rising(DateTimeOffset t) => 1000 + (decimal)(t - DateTimeOffset.UnixEpoch).TotalDays / 100;

    async Task<(string Id, string Account)> Bot(User u, int granularity = 3600)
    {
        f.Market.Path["ETH-USD"] = Rising;
        await u.Post("/api/strategies", new { name = "S" + Guid.NewGuid().ToString("N")[..8], spec = new { kind = "SmaCross", fast = 5, slow = 20 } });
        var version = (await u.Get("/api/strategies"))[0].GetProperty("versions")[0].S("id");
        var id = (await u.Post("/api/bots", new { name = "Watched", strategyVersionId = version, symbol = "ETH-USD", granularity, startingCash = 1_000, allocationPct = 95 })).S("id");
        await u.Post($"/api/bots/{id}/start", new { });
        return (id, (await u.Get("/api/bots"))[0].S("accountId"));
    }
    static async Task Limits(User u, string account, decimal dailyLoss = 2_500, decimal drawdown = 15, decimal exposure = 75_000) => await u.Put($"/api/paper/accounts/{account}/risk-policy", new
    {
        maxOrderNotional = 10_000, maxPositionNotional = 25_000, maxGrossExposure = exposure, maxDailyLoss = dailyLoss, maxDrawdownPct = drawdown, maxOpenPositions = 5, maxOrdersPerMinute = 10, maxQuoteAgeSeconds = 30,
        version = (await u.Get($"/api/paper/accounts/{account}")).GetProperty("risk").GetProperty("version").GetInt32(),
    });
    static async Task<(int Unread, JsonElement[] Items)> Alerts(User u) { var x = await u.Get("/api/alerts"); return (x.GetProperty("unread").GetInt32(), x.GetProperty("items").EnumerateArray().ToArray()); }

    [Fact] public async Task A_paused_bot_alerts_everyone_and_each_person_reads_for_themselves()
    {
        var owner = await f.NewOrg(); var viewer = await f.Join(owner, "viewer"); var stranger = await f.NewOrg();
        var (id, account) = await Bot(owner);
        Assert.Equal(0, (await Alerts(owner)).Unread);
        await owner.Put($"/api/paper/accounts/{account}/kill-switch", new { on = true });
        var (unread, items) = await Alerts(owner);
        var alert = Assert.Single(items);
        Assert.Equal((1, "Critical", "Watched", id), (unread, alert.S("severity"), alert.S("source"), alert.S("botId")));

        await owner.Post("/api/alerts/read", new { upTo = alert.GetProperty("id").GetInt64() - 1 });
        Assert.Equal(1, (await Alerts(owner)).Unread); // only what was seen is marked
        await owner.Post("/api/alerts/read", new { upTo = alert.GetProperty("id").GetInt64() });
        await owner.Post("/api/alerts/read", new { upTo = long.MaxValue });
        Assert.Equal(0, (await Alerts(owner)).Unread);
        Assert.Equal(1, (await Alerts(viewer)).Unread);
        var late = await f.Join(owner, "trader");
        var (lateUnread, lateItems) = await Alerts(late);
        Assert.Equal((0, 1), (lateUnread, lateItems.Length));
        await stranger.Post("/api/alerts/read", new { upTo = long.MaxValue });
        Assert.Empty((await Alerts(stranger)).Items);
        Assert.Equal(1, (await Alerts(viewer)).Unread);
        await using var c = new NpgsqlConnection(f.App);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE alerts SET message = ''"))).SqlState);
    }

    [Fact] public async Task A_bot_that_lost_its_starter_raises_a_critical_alert()
    {
        var owner = await f.NewOrg(); var trader = await f.Join(owner, "trader");
        await Bot(trader);
        Sql("UPDATE memberships SET role = 'viewer' WHERE user_id = (SELECT id FROM users WHERE email = @Email)", new { trader.Email });
        await Tick(); await Tick();
        Assert.Equal("Critical", Assert.Single((await Alerts(owner)).Items).S("severity"));
    }

    [Fact] public async Task Repeated_refusals_make_one_alert_a_day()
    {
        var u = await f.NewOrg(); var (id, account) = await Bot(u, 300);
        await Limits(u, account, exposure: 1); // bots size orders to the other limits, but not to this one
        for (var i = 0; i < 3; i++) { f.Clock.Offset = TimeSpan.FromMinutes(5 * i); await Tick(); }
        Assert.Equal(3, (await u.Get($"/api/bots/{id}/events")).EnumerateArray().Count(e => e.S("message").Contains("refused")));
        Assert.Contains("refused by the risk engine", Assert.Single((await Alerts(u)).Items).S("message"));
    }

    [Fact] public async Task A_bot_blocked_by_its_loss_limit_gets_one_alert_for_one_cause()
    {
        var u = await f.NewOrg(); var (id, account) = await Bot(u, 900);
        await Limits(u, account, dailyLoss: 1);
        await u.Get($"/api/paper/accounts/{account}");
        Sql("UPDATE account_days SET opening_equity = 1010 WHERE account_id = @a", new { a = Guid.Parse(account) });
        await Tick();
        Assert.Contains("refused", (await u.Get($"/api/bots/{id}/events")).ToString());
        Assert.StartsWith("Today's loss is 10.00. The limit is 1.00.", Assert.Single((await Alerts(u)).Items).S("message"));
    }

    [Fact] public async Task A_loss_limit_warns_at_eighty_percent_then_when_reached()
    {
        var u = await f.NewOrg(); var account = await u.NewAccount();
        await Limits(u, account, dailyLoss: 100, drawdown: 50);
        await u.Order(account, "Buy", 100, symbol: "ETH-USD"); // about 1,000 at 10 each
        await Watch();
        Assert.Empty((await Alerts(u)).Items);
        f.Market.Ask["ETH-USD"] = 9.3m; await Watch(); await Watch();
        var first = Assert.Single((await Alerts(u)).Items);
        Assert.Equal("Warning", first.S("severity"));
        f.Market.Ask["ETH-USD"] = 8m; await Watch(); await Watch();
        var items = (await Alerts(u)).Items;
        Assert.Equal(["Critical", "Warning"], items.Select(x => x.S("severity")));
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("botId").ValueKind);
        // The alert and the risk engine agree.
        Assert.Contains("MAX_DAILY_LOSS", (await u.Order(account, "Buy", 1, symbol: "ETH-USD")).ToString());
    }

    [Fact] public async Task Recovering_from_a_reached_limit_raises_no_late_warning()
    {
        var u = await f.NewOrg(); var account = await u.NewAccount();
        await Limits(u, account, dailyLoss: 100, drawdown: 1); // about 1% of 10,000, so both limits move together
        await u.Order(account, "Buy", 100, symbol: "ETH-USD");
        f.Market.Ask["ETH-USD"] = 8m; await Watch();
        f.Market.Ask["ETH-USD"] = 9.3m; await Watch();
        Assert.Equal(["Critical", "Critical"], (await Alerts(u)).Items.Select(x => x.S("severity")));
        // Buying works again, as the alert says.
        Assert.Equal("Filled", (await u.Order(account, "Buy", 1, symbol: "ETH-USD")).S("status"));
    }

    [Fact] public async Task A_loss_taken_by_selling_everything_is_still_noticed()
    {
        var u = await f.NewOrg(); var account = await u.NewAccount();
        await Limits(u, account, dailyLoss: 20, drawdown: 50);
        // Holding costs about 16 (spread and one fee). Only the second fee, paid by the sale itself, takes the loss past 20.
        await u.Order(account, "Buy", 100, symbol: "ETH-USD");
        await u.Order(account, "Sell", 100, symbol: "ETH-USD");
        Assert.DoesNotContain((await Alerts(u)).Items, x => x.S("severity") == "Critical");
        await Watch();
        Assert.Contains((await Alerts(u)).Items, x => x.S("severity") == "Critical");
    }

    [Fact] public async Task A_drawdown_alert_appears_once_per_peak()
    {
        var u = await f.NewOrg(); var account = await u.NewAccount(1_000);
        await Limits(u, account, drawdown: 10);
        await u.Order(account, "Buy", 90, symbol: "ETH-USD"); f.Market.Ask["ETH-USD"] = 8m;
        await Watch(); f.Market.Ask["ETH-USD"] = 7.9m; await Watch();
        Assert.Contains("below its peak", Assert.Single((await Alerts(u)).Items).S("message"));
    }

    [Fact] public async Task A_short_outage_is_quiet_and_a_long_one_alerts_once()
    {
        var u = await f.NewOrg(); var (id, _) = await Bot(u, 21600);
        void Ago(int minutes) => Sql("UPDATE bots SET problem_since = now() - make_interval(mins => @minutes) WHERE id = @b AND problem_since IS NOT NULL", new { b = Guid.Parse(id), minutes });
        f.Market.Down = true;
        await Tick(); Ago(8); await Tick();
        Assert.Empty((await Alerts(u)).Items);
        Ago(11); await Tick(); await Tick(); await Tick();
        Assert.Contains("unable to decide", Assert.Single((await Alerts(u)).Items).S("message"));
        f.Market.Down = false; await Tick();
        await using var c = new NpgsqlConnection(f.Admin);
        Assert.Null(await c.QuerySingleAsync<DateTime?>("SELECT problem_since FROM bots WHERE id = @b", new { b = Guid.Parse(id) }));
    }

    [Fact] public async Task Time_the_server_was_off_is_reported()
    {
        var u = await f.NewOrg(); var (id, _) = await Bot(u);
        Sql("UPDATE bots SET last_heartbeat = now() - interval '3 hours' WHERE id = @b", new { b = Guid.Parse(id) });
        await Tick(); await Tick();
        Assert.Contains("for 3 hours", Assert.Single((await Alerts(u)).Items).S("message"));
        // A pause is not an outage.
        await u.Post($"/api/bots/{id}/pause", new { });
        Sql("UPDATE bots SET last_heartbeat = now() - interval '3 hours' WHERE id = @b", new { b = Guid.Parse(id) });
        await u.Post($"/api/bots/{id}/start", new { }); await Tick();
        Assert.Single((await Alerts(u)).Items);
    }

    [Fact] public async Task History_matches_the_account_and_stays_private()
    {
        var u = await f.NewOrg(); var (_, account) = await Bot(u);
        await Tick();
        f.Clock.Offset = TimeSpan.FromHours(2);
        var h = await u.Get($"/api/paper/accounts/{account}/history");
        var points = h.GetProperty("points").EnumerateArray().ToArray();
        Assert.Equal(300, h.GetProperty("granularity").GetInt32());
        Assert.InRange(points.Length, 23, 25);
        Assert.Equal(1_000, points[0].D("equity"));
        var now = await u.Get($"/api/paper/accounts/{account}");
        var held = now.GetProperty("positions")[0].D("quantity");
        var opened = points[^1].GetProperty("time").GetDateTimeOffset().AddMinutes(-5);
        Assert.Equal(now.D("cash") + held * Rising(opened), points[^1].D("equity"), 8);
        // A longer life uses wider bars, so the chart always covers all of it.
        Sql("UPDATE paper_accounts SET created_at = now() - interval '30 days' WHERE id = @a", new { a = Guid.Parse(account) });
        h = await u.Get($"/api/paper/accounts/{account}/history");
        Assert.Equal(21600, h.GetProperty("granularity").GetInt32());
        Assert.InRange(h.GetProperty("points").GetArrayLength(), 119, 123);
        var stranger = await f.NewOrg();
        await stranger.Fails(404, stranger.Http.GetAsync($"/api/paper/accounts/{account}/history"));
    }

    [Fact] public async Task Recording_a_problem_waits_for_the_account_before_it_locks_the_bot()
    {
        var u = await f.NewOrg(); var (id, account) = await Bot(u, 21600); f.Market.Down = true;
        Sql("UPDATE bots SET problem_since = now() - interval '1 hour' WHERE id = @b", new { b = Guid.Parse(id) });
        await using var c = new NpgsqlConnection(f.Admin); await c.OpenAsync(TestContext.Current.CancellationToken);
        await using var tx = await c.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await c.ExecuteAsync("SELECT 1 FROM paper_accounts WHERE id = @a FOR UPDATE", new { a = Guid.Parse(account) }); // as pausing does first
        var tick = Tick();
        await using (var watch = new NpgsqlConnection(f.Admin))
            for (var i = 0; await watch.QuerySingleAsync<int>("SELECT count(*)::int FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'") == 0; i++)
            { Assert.True(i < 100, "The runner never reached the account lock."); await Task.Delay(50, TestContext.Current.CancellationToken); }
        // Fails at once if the waiting runner already holds the bot, which would be half of a deadlock.
        await c.ExecuteAsync("SELECT 1 FROM bots WHERE id = @b FOR UPDATE NOWAIT", new { b = Guid.Parse(id) });
        await tx.CommitAsync(TestContext.Current.CancellationToken);
        await tick;
        Assert.Single((await Alerts(u)).Items);
    }
}
