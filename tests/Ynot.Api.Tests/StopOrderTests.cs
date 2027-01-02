using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ynot.Api;

[Collection("api")]
public class StopOrderTests(ApiFixture f) : IDisposable
{
    public void Dispose()
    {
        f.Market.Ask["ETH-USD"] = 10m; f.Market.Age = TimeSpan.Zero; f.Market.Down = false;
        using var c = new NpgsqlConnection(f.Admin);
        c.Execute("UPDATE orders SET status = 'Cancelled' WHERE status = 'Open'; UPDATE positions SET quantity = 0");
    }
    Task Watch() => f.Services.GetRequiredService<PaperMonitor>().RunOnce(true, TestContext.Current.CancellationToken);
    static object Body(decimal quantity, decimal? stop, string? id = null) => new { clientOrderId = id ?? Guid.NewGuid().ToString(), symbol = "ETH-USD", side = "Sell", type = "Stop", quantity, stopPrice = stop };
    static Task<JsonElement> Stop(User u, string account, decimal quantity, decimal stop) => u.Post($"/api/paper/accounts/{account}/orders", Body(quantity, stop));
    static async Task<JsonElement> Find(User u, string account, string id) => (await u.Get($"/api/paper/accounts/{account}/orders")).EnumerateArray().Single(o => o.S("id") == id);
    static async Task<string[]> Alerts(User u) => [.. (await u.Get("/api/alerts")).GetProperty("items").EnumerateArray().Select(x => $"{x.S("severity")}: {x.S("message")}")];

    /// <summary>An account that bought 100 ETH at 10. The bid is 1% below the ask, so 9.90.</summary>
    async Task<(User, string)> Holder()
    {
        var u = await f.NewOrg(); var account = await u.NewAccount();
        Assert.Equal("Filled", (await u.Order(account, "Buy", 100, symbol: "ETH-USD")).S("status"));
        return (u, account);
    }

    [Fact] public async Task A_stop_waits_then_sells_once_at_the_market_and_says_so()
    {
        var (u, account) = await Holder();
        var placed = await Stop(u, account, 100, 9);
        Assert.Equal("Open", placed.S("status"));
        Assert.Equal(9m, placed.D("stopPrice"));
        f.Market.Ask["ETH-USD"] = 9.2m; await Watch(); // the bid is 9.108, still above the stop
        Assert.Equal("Open", (await Find(u, account, placed.S("id"))).S("status"));

        f.Market.Ask["ETH-USD"] = 8m; await Watch(); await Watch(); // the bid jumps to 7.92
        var sold = await Find(u, account, placed.S("id"));
        Assert.Equal("Filled", sold.S("status"));
        Assert.Equal(7.91m, sold.D("fillPrice"));
        var after = await u.Get($"/api/paper/accounts/{account}");
        Assert.Empty(after.GetProperty("positions").EnumerateArray());
        Assert.Equal(["Warning: A stop order sold 100 ETH-USD at 7.91. The stop price was 9.00."], await Alerts(u));
        f.Market.Ask["ETH-USD"] = 5m; await Watch();
        Assert.Equal(after.D("cash"), (await u.Get($"/api/paper/accounts/{account}")).D("cash"));
    }

    [Fact] public async Task A_stop_reserves_what_it_will_sell_until_it_is_cancelled()
    {
        var (u, account) = await Holder();
        var stop = await Stop(u, account, 80, 9);
        var refused = await u.Order(account, "Sell", 30, symbol: "ETH-USD");
        Assert.Equal(["INSUFFICIENT_POSITION"], refused.Codes());
        Assert.Contains("Cancel one of them first", refused.GetProperty("reasons").ToString());
        Assert.Equal("Filled", (await u.Order(account, "Sell", 20, symbol: "ETH-USD")).S("status"));
        await u.Ok(u.Http.DeleteAsync($"/api/paper/accounts/{account}/orders/{stop.S("id")}"));
        Assert.Equal("Filled", (await u.Order(account, "Sell", 80, symbol: "ETH-USD")).S("status"));
        f.Market.Ask["ETH-USD"] = 5m; await Watch();
        Assert.Equal("Cancelled", (await Find(u, account, stop.S("id"))).S("status"));
    }

    [Fact] public async Task A_stop_never_acts_on_an_old_or_missing_price()
    {
        var (u, account) = await Holder();
        var id = (await Stop(u, account, 100, 9)).S("id");
        f.Market.Ask["ETH-USD"] = 8m; f.Market.Age = TimeSpan.FromMinutes(5); await Watch();
        Assert.Equal("Open", (await Find(u, account, id)).S("status"));
        f.Market.Age = TimeSpan.Zero; f.Market.Down = true; await Watch();
        Assert.Equal("Open", (await Find(u, account, id)).S("status"));
        f.Market.Down = false; await Watch();
        Assert.Equal("Filled", (await Find(u, account, id)).S("status"));
    }

    [Fact] public async Task A_stop_still_sells_after_a_loss_limit_blocks_buying()
    {
        var (u, account) = await Holder();
        var id = (await Stop(u, account, 100, 5)).S("id");
        await u.Put($"/api/paper/accounts/{account}/risk-policy", new { maxOrderNotional = 10_000, maxPositionNotional = 25_000, maxGrossExposure = 75_000, maxDailyLoss = 50, maxDrawdownPct = 15, maxOpenPositions = 5, maxOrdersPerMinute = 10, maxQuoteAgeSeconds = 30, version = 1 });
        f.Market.Ask["ETH-USD"] = 7m; await Watch();
        Assert.Contains("MAX_DAILY_LOSS", (await u.Order(account, "Buy", 1, symbol: "ETH-USD")).Codes());
        f.Market.Ask["ETH-USD"] = 4m; await Watch();
        Assert.Equal("Filled", (await Find(u, account, id)).S("status"));
    }

    [Fact] public async Task A_stop_that_cannot_sell_is_cancelled_with_a_critical_alert()
    {
        var (u, account) = await Holder();
        var id = (await Stop(u, account, 1, 9)).S("id");
        f.Market.Ask["ETH-USD"] = 0.5m; await Watch(); // worth less than the smallest order
        Assert.Equal("Cancelled", (await Find(u, account, id)).S("status"));
        Assert.Contains(await Alerts(u), a => a.StartsWith("Critical: A stop order for ETH-USD could not sell and was cancelled."));
    }

    [Fact] public async Task The_kill_switch_cancels_stops()
    {
        var (u, account) = await Holder();
        var id = (await Stop(u, account, 100, 9)).S("id");
        await u.Put($"/api/paper/accounts/{account}/kill-switch", new { on = true });
        f.Market.Ask["ETH-USD"] = 8m; await Watch();
        Assert.Equal("Cancelled", (await Find(u, account, id)).S("status"));
        Assert.Single((await u.Get($"/api/paper/accounts/{account}")).GetProperty("positions").EnumerateArray());
    }

    [Fact] public async Task Wrong_stops_are_refused()
    {
        var (u, account) = await Holder();
        var url = $"/api/paper/accounts/{account}/orders";
        Assert.Equal(["STOP_ABOVE_MARKET"], (await Stop(u, account, 100, 9.9m)).Codes());
        await u.Fails(400, u.Http.PostAsJsonAsync(url, Body(100, null)), "INVALID_REQUEST");
        // Sending the same order again is safe. The same ID with another stop price is not the same order.
        var id = Guid.NewGuid().ToString();
        var first = await u.Post(url, Body(50, 9, id));
        Assert.Equal(first.S("id"), (await u.Post(url, Body(50, 9, id))).S("id"));
        await u.Fails(409, u.Http.PostAsJsonAsync(url, Body(50, 8, id)), "DUPLICATE_ORDER_ID");

        await u.Post("/api/strategies", new { name = "S", spec = new { kind = "SmaCross", fast = 5, slow = 20 } });
        var version = (await u.Get("/api/strategies"))[0].GetProperty("versions")[0].S("id");
        await u.Post("/api/bots", new { name = "B", strategyVersionId = version, symbol = "ETH-USD", granularity = 3600, startingCash = 1_000, allocationPct = 95 });
        var botAccount = (await u.Get("/api/bots"))[0].S("accountId");
        await u.Order(botAccount, "Buy", 10, symbol: "ETH-USD");
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/paper/accounts/{botAccount}/orders", Body(10, 9)), "BOT_ACCOUNT");
    }

    [Fact] public async Task An_open_stop_stays_listed_behind_many_newer_orders()
    {
        var (u, account) = await Holder();
        var id = (await Stop(u, account, 100, 9)).S("id");
        await using (var c = new NpgsqlConnection(f.Admin))
            await c.ExecuteAsync("""
                INSERT INTO orders (id, org_id, account_id, client_order_id, symbol, side, type, quantity, status, created_by, created_at)
                SELECT gen_random_uuid(), org_id, account_id, 'filler-' || n, symbol, 'Buy', 'Market', 1, 'Rejected', created_by, now() + n * interval '1 second' FROM orders, generate_series(1, 120) n WHERE id = @id::uuid
                """, new { id });
        var listed = (await u.Get($"/api/paper/accounts/{account}/orders")).EnumerateArray().ToList();
        Assert.Equal(101, listed.Count);
        Assert.Equal(id, listed[^1].S("id"));
    }
}
