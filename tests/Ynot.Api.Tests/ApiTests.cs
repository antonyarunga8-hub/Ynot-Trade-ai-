using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ynot.Api;

static class JsonX
{
    public static string S(this JsonElement e, string name) => e.GetProperty(name).GetString()!;
    public static decimal D(this JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    public static string[] Codes(this JsonElement order) => order.GetProperty("reasons").EnumerateArray().Select(x => x.S("code")).ToArray();
}

[Collection("api")]
public class IdentityTests(ApiFixture f)
{
    [Theory]
    [InlineData("/api/me"), InlineData("/api/paper/accounts"), InlineData("/api/backtests"), InlineData("/api/audit"), InlineData("/api/members"), InlineData("/api/market/status")]
    public async Task Everything_requires_sign_in(string url) => Assert.Equal(401, (int)(await f.Anonymous().GetAsync(url)).StatusCode);

    [Fact] public async Task Session_lifecycle()
    {
        var u = await f.NewOrg("Acme");
        var me = await u.Get("/api/me");
        Assert.Equal(("Acme", "owner", u.Email), (me.S("organization"), me.S("role"), me.S("email")));
        await u.Post("/api/auth/logout", new { });
        await u.Fails(401, u.Http.GetAsync("/api/me"));
        await u.Fails(401, u.Http.PostAsJsonAsync("/api/auth/login", new { u.Email, password = "wrong" }), "LOGIN_FAILED");
        await u.Post("/api/auth/login", new { u.Email, User.Password });
        await u.Get("/api/me");
    }

    [Fact] public async Task Logout_revokes_the_token_on_the_server()
    {
        var u = new User(f.Anonymous(), $"{Guid.NewGuid():N}@example.test");
        var r = await u.Http.PostAsJsonAsync("/api/auth/register", new { u.Email, User.Password, organizationName = "x" });
        var cookie = r.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("httponly", cookie); Assert.Contains("samesite=strict", cookie); Assert.Contains("secure", cookie);
        await u.Post("/api/auth/logout", new { });
        var replay = f.Anonymous();
        replay.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        Assert.Equal(401, (int)(await replay.GetAsync("/api/me")).StatusCode);
    }

    [Fact] public async Task Account_locks_after_repeated_failures()
    {
        var u = await f.NewOrg();
        for (var i = 0; i < 5; i++) await u.Fails(401, u.Http.PostAsJsonAsync("/api/auth/login", new { u.Email, password = "wrong" }));
        await u.Fails(401, u.Http.PostAsJsonAsync("/api/auth/login", new { u.Email, User.Password }), "LOGIN_FAILED");
    }

    [Fact] public async Task Weak_password_and_duplicate_email_are_refused()
    {
        var u = await f.NewOrg();
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/auth/register", new { email = "a@example.test", password = "short", organizationName = "x" }));
        await u.Fails(409, u.Http.PostAsJsonAsync("/api/auth/register", new { u.Email, User.Password, organizationName = "x" }), "EMAIL_IN_USE");
    }

    [Fact] public async Task Writes_without_the_csrf_header_are_refused() =>
        Assert.Equal(403, (int)(await f.Anonymous(csrf: false).PostAsJsonAsync("/api/auth/login", new { })).StatusCode);

    [Fact] public async Task Invitation_works_once_and_only_for_its_email()
    {
        var owner = await f.NewOrg();
        var email = $"{Guid.NewGuid():N}@example.test";
        var invitationToken = (await owner.Post("/api/invitations", new { email, role = "viewer" })).S("token");
        var http = f.Anonymous();
        await owner.Fails(400, http.PostAsJsonAsync("/api/auth/register", new { email = "other@example.test", User.Password, invitationToken }), "INVITATION_INVALID");
        await owner.Ok(http.PostAsJsonAsync("/api/auth/register", new { email, User.Password, invitationToken }));
        await owner.Fails(400, f.Anonymous().PostAsJsonAsync("/api/auth/register", new { email, User.Password, invitationToken }), "INVITATION_INVALID");
        await owner.Fails(400, owner.Http.PostAsJsonAsync("/api/invitations", new { email = "x@example.test", role = "owner" }));
    }

    [Fact] public async Task Roles_are_enforced_by_the_server()
    {
        var owner = await f.NewOrg();
        var account = await owner.NewAccount();
        var trader = await f.Join(owner, "trader"); var analyst = await f.Join(owner, "analyst"); var viewer = await f.Join(owner, "viewer");
        var order = new { clientOrderId = Guid.NewGuid().ToString(), symbol = "BTC-USD", side = "Buy", type = "Market", quantity = 1 };
        foreach (var u in new[] { analyst, viewer })
        {
            await u.Get($"/api/paper/accounts/{account}");
            await u.Fails(403, u.Http.PostAsJsonAsync($"/api/paper/accounts/{account}/orders", order), "NOT_PERMITTED");
            await u.Fails(403, u.Http.PutAsJsonAsync($"/api/paper/accounts/{account}/kill-switch", new { on = true }));
        }
        await viewer.Fails(403, viewer.Http.PostAsJsonAsync("/api/backtests", new { }));
        foreach (var u in new[] { trader, analyst, viewer })
        {
            await u.Fails(403, u.Http.GetAsync("/api/audit")); await u.Fails(403, u.Http.GetAsync("/api/members"));
            await u.Fails(403, u.Http.PostAsJsonAsync("/api/invitations", new { email = "x@example.test", role = "admin" }));
            await u.Fails(403, u.Http.PutAsJsonAsync($"/api/paper/accounts/{account}/risk-policy", new { }));
        }
        Assert.Equal("Filled", (await trader.Order(account, "Buy", 1)).S("status"));
        // A trader can stop trading but cannot restart it.
        await trader.Put($"/api/paper/accounts/{account}/kill-switch", new { on = true });
        await trader.Fails(403, trader.Http.PutAsJsonAsync($"/api/paper/accounts/{account}/kill-switch", new { on = false }));
        await owner.Put($"/api/paper/accounts/{account}/kill-switch", new { on = false });
    }
}

[Collection("api")]
public class TenantIsolationTests(ApiFixture f)
{
    [Fact] public async Task Another_tenant_sees_and_changes_nothing()
    {
        var a = await f.NewOrg("A"); var b = await f.NewOrg("B");
        var account = await a.NewAccount();
        var open = (await a.Order(account, "Buy", 1, limit: 50)).S("id");
        var backtest = (await a.Post("/api/backtests", Backtests.Request())).S("id");
        var url = $"/api/paper/accounts/{account}";
        await b.Fails(404, b.Http.GetAsync(url));
        await b.Fails(404, b.Http.GetAsync($"/api/backtests/{backtest}"));
        await b.Fails(404, b.Http.PostAsJsonAsync($"{url}/orders", new { clientOrderId = Guid.NewGuid().ToString(), symbol = "BTC-USD", side = "Buy", type = "Market", quantity = 1 }));
        await b.Fails(404, b.Http.DeleteAsync($"{url}/orders/{open}"));
        await b.Fails(404, b.Http.PutAsJsonAsync($"{url}/kill-switch", new { on = true }));
        Assert.Equal(0, (await b.Get($"{url}/orders")).GetArrayLength());
        Assert.Equal(0, (await b.Get("/api/paper/accounts")).GetArrayLength());
        Assert.Equal(0, (await b.Get("/api/backtests")).GetArrayLength());
        Assert.Equal(1, (await b.Get("/api/members")).GetArrayLength());
        Assert.DoesNotContain(account, (await b.Get("/api/audit")).ToString());
        Assert.Equal("Open", (await a.Get($"{url}/orders"))[0].S("status"));
    }

    [Fact] public async Task Database_itself_hides_tenants_even_from_a_query_with_no_filter()
    {
        var a = await f.NewOrg(); await a.NewAccount();
        await using var c = new NpgsqlConnection(f.App);
        await c.OpenAsync(TestContext.Current.CancellationToken);
        // Every table with an org_id must be protected, including ones added later. Sessions are looked up by secret token.
        var tables = (await c.QueryAsync<(string Name, bool Rls)>("""
            SELECT c.relname, c.relrowsecurity FROM pg_class c JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'org_id'
            WHERE c.relkind = 'r' AND c.relnamespace = 'public'::regnamespace AND c.relname <> 'sessions'
            """)).ToList();
        Assert.True(tables.Count >= 10);
        foreach (var (name, rls) in tables)
        {
            Assert.True(rls, $"{name} has no row-level security");
            Assert.Equal(0, await c.QuerySingleAsync<int>($"SELECT count(*)::int FROM {name}"));
        }
        var bypass = await c.QuerySingleAsync<bool>("SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user");
        Assert.False(bypass);
    }

    [Theory, InlineData("audit_log"), InlineData("executions"), InlineData("backtests")]
    public async Task History_cannot_be_rewritten_by_the_application(string table)
    {
        await using var c = new NpgsqlConnection(f.App);
        foreach (var sql in new[] { $"DELETE FROM {table}", $"UPDATE {table} SET org_id = org_id", $"TRUNCATE {table}" })
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(sql))).SqlState);
    }
}

/// <summary>One class, so these tests run one at a time while they change the shared synthetic market.</summary>
[Collection("api")]
public class TradingTests(ApiFixture f) : IDisposable
{
    readonly PaperMonitor monitor = f.Services.GetRequiredService<PaperMonitor>();
    public void Dispose() { f.Market.Ask["ETH-USD"] = 10m; }

    [Fact] public async Task Round_trip_keeps_cash_position_and_result_consistent()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount();
        var buy = await u.Order(id, "Buy", 2);
        Assert.Equal("Filled", buy.S("status"));
        Assert.Equal(100.02m, buy.D("fillPrice"));
        var after = await u.Get($"/api/paper/accounts/{id}");
        Assert.Equal(10_000m - 200.04m * 1.006m, after.D("cash"));
        Assert.Equal(after.D("cash") + 2 * 99m, after.D("equity"));
        Assert.Equal("Synthetic", after.GetProperty("positions")[0].S("quoteStatus"));
        var sell = await u.Order(id, "Sell", 2);
        var end = await u.Get($"/api/paper/accounts/{id}");
        Assert.Equal(0, end.GetProperty("positions").GetArrayLength());
        Assert.Equal(10_000m + sell.D("realizedPnl"), end.D("cash"), 10);
    }

    [Fact] public async Task Repeating_an_order_id_does_not_trade_twice()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount(); var key = Guid.NewGuid().ToString();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => u.Order(id, "Buy", 1, id: key)));
        Assert.Single(results.Select(r => r.S("id")).Distinct());
        Assert.Equal(1, (await u.Get($"/api/paper/accounts/{id}")).GetProperty("positions")[0].D("quantity"));
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/paper/accounts/{id}/orders", new { clientOrderId = key, symbol = "BTC-USD", side = "Buy", type = "Market", quantity = 3 }), "DUPLICATE_ORDER_ID");
    }

    [Fact] public async Task Parallel_orders_cannot_overspend()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount(1_000);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => u.Order(id, "Buy", 4)));
        Assert.Equal(2, results.Count(r => r.S("status") == "Filled"));
        Assert.All(results.Where(r => r.S("status") == "Rejected"), r => Assert.Contains("INSUFFICIENT_CASH", r.Codes()));
    }

    [Fact] public async Task Risk_rejection_is_recorded_with_reasons_and_changes_nothing()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount(1_000_000);
        var r = await u.Order(id, "Buy", 101);
        Assert.Equal("Rejected", r.S("status")); Assert.Contains("MAX_ORDER_SIZE", r.Codes());
        Assert.Contains("INSUFFICIENT_POSITION", (await u.Order(id, "Sell", 1)).Codes());
        Assert.Equal(1_000_000m, (await u.Get($"/api/paper/accounts/{id}")).D("cash"));
        Assert.Contains("order.rejected", (await u.Get("/api/audit")).ToString());
    }

    [Fact] public async Task Limit_order_rests_then_fills_on_the_server()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount(); var ct = TestContext.Current.CancellationToken;
        Assert.Equal("Open", (await u.Order(id, "Buy", 10, limit: 9, symbol: "ETH-USD")).S("status"));
        await monitor.RunOnce(true, ct);
        Assert.Equal("Open", (await u.Get($"/api/paper/accounts/{id}/orders"))[0].S("status"));
        f.Market.Ask["ETH-USD"] = 8.5m;
        await monitor.RunOnce(true, ct);
        await monitor.RunOnce(true, ct);
        var order = (await u.Get($"/api/paper/accounts/{id}/orders"))[0];
        Assert.Equal("Filled", order.S("status"));
        Assert.Equal(8.51m, order.D("fillPrice"));
        Assert.Equal(10, (await u.Get($"/api/paper/accounts/{id}")).GetProperty("positions")[0].D("quantity"));
    }

    [Fact] public async Task Resting_order_is_cancelled_when_limits_tighten()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount();
        await u.Order(id, "Buy", 10, limit: 9, symbol: "ETH-USD");
        await u.Put($"/api/paper/accounts/{id}/risk-policy", Policy(version: 1, order: 50));
        f.Market.Ask["ETH-USD"] = 8m;
        await monitor.RunOnce(false, TestContext.Current.CancellationToken);
        var order = (await u.Get($"/api/paper/accounts/{id}/orders"))[0];
        Assert.Equal("Cancelled", order.S("status")); Assert.Contains("MAX_ORDER_SIZE", order.Codes());
    }

    [Fact] public async Task Kill_switch_cancels_open_orders_and_blocks_new_ones()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount();
        await u.Order(id, "Buy", 1, limit: 50);
        await u.Put($"/api/paper/accounts/{id}/kill-switch", new { on = true });
        Assert.Equal("Cancelled", (await u.Get($"/api/paper/accounts/{id}/orders"))[0].S("status"));
        Assert.Contains("KILL_SWITCH", (await u.Order(id, "Buy", 1)).Codes());
    }

    [Fact] public async Task Provider_failure_fails_safely()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount();
        await u.Order(id, "Buy", 1);
        try
        {
            f.Market.Down = true;
            Assert.Contains("QUOTE_UNAVAILABLE", (await u.Order(id, "Buy", 1)).Codes());
            var a = await u.Get($"/api/paper/accounts/{id}");
            Assert.False(a.GetProperty("valuationReliable").GetBoolean());
            Assert.Equal(JsonValueKind.Null, a.GetProperty("equity").ValueKind);
            f.Market.Down = false; f.Market.Age = TimeSpan.FromMinutes(5);
            Assert.Contains("QUOTE_STALE", (await u.Order(id, "Sell", 1)).Codes());
        }
        finally { f.Market.Down = false; f.Market.Age = TimeSpan.Zero; }
    }

    [Fact] public async Task Daily_loss_limit_blocks_buys_but_allows_closing()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount();
        await u.Order(id, "Buy", 500, symbol: "ETH-USD");
        f.Market.Ask["ETH-USD"] = 4m;
        Assert.Contains("MAX_DAILY_LOSS", (await u.Order(id, "Buy", 1)).Codes());
        Assert.Equal("Filled", (await u.Order(id, "Sell", 500, symbol: "ETH-USD")).S("status"));
    }

    [Fact] public async Task Policy_has_system_bounds_and_detects_concurrent_edits()
    {
        var u = await f.NewOrg(); var id = await u.NewAccount(); var url = $"/api/paper/accounts/{id}/risk-policy";
        await u.Fails(400, u.Http.PutAsJsonAsync(url, Policy(1, drawdown: 99)));
        await u.Put(url, Policy(1, order: 500));
        await u.Fails(409, u.Http.PutAsJsonAsync(url, Policy(1, order: 900)), "POLICY_CHANGED");
    }

    static object Policy(int version, decimal order = 10_000, decimal drawdown = 15) => new
    {
        maxOrderNotional = order, maxPositionNotional = 25_000, maxGrossExposure = 75_000, maxDailyLoss = 2_500, maxDrawdownPct = drawdown,
        maxOpenPositions = 5, maxOrdersPerMinute = 10, maxQuoteAgeSeconds = 30, version,
    };
}

[Collection("api")]
public class Backtests(ApiFixture f)
{
    public static object Request(string symbol = "BTC-USD") => new { symbol, granularity = 3600, bars = 500, strategy = new { kind = "SmaCross", fast = 5, slow = 20 } };

    [Fact] public async Task Result_is_stored_and_reproducible()
    {
        var u = await f.NewOrg();
        var a = await u.Get("/api/backtests/" + (await u.Post("/api/backtests", Request())).S("id"));
        var calls = f.Market.CandleCalls;
        var b = await u.Get("/api/backtests/" + (await u.Post("/api/backtests", Request())).S("id"));
        Assert.Equal(calls, f.Market.CandleCalls); // the second run reads stored candles
        Assert.Equal((a.S("dataSha256"), a.GetProperty("result").ToString()), (b.S("dataSha256"), b.GetProperty("result").ToString()));
        Assert.Equal(("Simulated", "synthetic-test-fixture"), (a.S("status"), a.S("dataSource")));
    }

    [Fact] public async Task Missing_bars_are_reported_not_invented()
    {
        var u = await f.NewOrg();
        f.Market.Gap = t => t.Hour == 3;
        try
        {
            var id = (await u.Post("/api/backtests", Request("SOL-USD"))).S("id");
            var r = await u.Get("/api/backtests/" + id);
            Assert.InRange(r.GetProperty("missingBars").GetInt32(), 20, 21);
            Assert.Equal(500, r.GetProperty("missingBars").GetInt32() + r.GetProperty("bars").GetInt32());
        }
        finally { f.Market.Gap = _ => false; }
    }

    [Fact] public async Task Invalid_settings_are_refused()
    {
        var u = await f.NewOrg();
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/backtests", new { symbol = "BTC-USD", granularity = 3600, bars = 500, strategy = new { kind = "SmaCross", fast = 50, slow = 20 } }));
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/backtests", new { symbol = "BTC-USD", granularity = 7, bars = 500, strategy = new { kind = "SmaCross" } }));
    }
}
