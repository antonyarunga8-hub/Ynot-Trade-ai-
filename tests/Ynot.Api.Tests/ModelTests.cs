using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ynot.Api;

[Collection("api")]
public class ModelApiTests(ApiFixture f) : IDisposable
{
    static CancellationToken Ct => TestContext.Current.CancellationToken;
    static readonly object Request = new { symbol = "BTC-USD", granularity = 3600, kind = "Logistic", horizon = 1, bars = 3000 };
    public void Dispose()
    {
        (f.Trainer.Skill, f.Trainer.Down, f.Trainer.Hold) = (5, false, Task.CompletedTask); f.Clock.Offset = TimeSpan.Zero;
        using var c = new NpgsqlConnection(f.Admin);
        c.Execute("UPDATE bots SET status = 'Stopped'");
    }

    static async Task<JsonElement> Finished(User u, string id)
    {
        for (var i = 0; i < 300; i++) { var m = await u.Get($"/api/models/{id}"); if (m.S("status") != "Training") return m; await Task.Delay(100, Ct); }
        throw new TimeoutException("Training did not finish.");
    }
    static async Task<JsonElement> Train(User u, object? request = null) => await Finished(u, (await u.Post("/api/models", request ?? Request)).S("id"));

    [Fact] public async Task Good_model_passes_drives_a_bot_and_stops_when_retired()
    {
        var u = await f.NewOrg();
        var m = await Train(u);
        Assert.True(m.S("status") == "Passed", m.ToString());
        Assert.Equal(64, m.S("dataSha256").Length); Assert.Equal("test trainer", m.S("trainer"));
        await u.Post($"/api/models/{m.S("id")}/strategy", new { name = "Model strategy" });
        var version = (await u.Get("/api/strategies"))[0].GetProperty("versions")[0].S("id");
        object Bot(string symbol, int granularity) => new { name = "Bot", strategyVersionId = version, symbol, granularity, startingCash = 1000 };
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/bots", Bot("ETH-USD", 3600)));
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/bots", Bot("BTC-USD", 900)));
        var bot = (await u.Post("/api/bots", Bot("BTC-USD", 3600))).S("id");

        // Move to a rising part of the synthetic wave.
        var store = f.Services.GetRequiredService<CandleStore>();
        while (Math.Cos(store.LatestBar(3600).ToUnixTimeSeconds() / 3600 / 12.0) < 0.9) f.Clock.Offset += TimeSpan.FromHours(1);
        await u.Post($"/api/bots/{bot}/start", new { });
        var runner = f.Services.GetRequiredService<BotRunner>();
        await runner.RunOnce(Ct);
        var state = (await u.Get("/api/bots"))[0];
        Assert.Contains("Bought", state.S("note")); Assert.Contains("chance of a rise", state.S("note"));
        var order = Assert.Single((await u.Get($"/api/paper/accounts/{state.S("accountId")}/orders")).EnumerateArray());
        Assert.Equal("Filled", order.S("status"));

        await u.Post($"/api/models/{m.S("id")}/retire", new { });
        await runner.RunOnce(Ct);
        state = (await u.Get("/api/bots"))[0];
        Assert.Equal("Paused", state.S("status")); Assert.Contains("no longer approved", state.S("note"));
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/models/{m.S("id")}/strategy", new { name = "Again" }), "MODEL_NOT_APPROVED");
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/models/{m.S("id")}/retire", new { }), "MODEL_NOT_ACTIVE");
    }

    [Fact] public async Task Useless_model_is_kept_but_cannot_trade()
    {
        var u = await f.NewOrg(); f.Trainer.Skill = 0;
        var m = await Train(u);
        Assert.Equal("Rejected", m.S("status"));
        await u.Fails(409, u.Http.PostAsJsonAsync($"/api/models/{m.S("id")}/strategy", new { name = "Sneaky" }), "MODEL_NOT_APPROVED");
        var spec = new { kind = "Model", modelId = m.S("id") };
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/strategies", new { name = "Sneaky", spec }));
        await u.Fails(400, u.Http.PostAsJsonAsync("/api/backtests", new { symbol = "BTC-USD", granularity = 3600, bars = 500, strategy = spec }));
        Assert.Equal(0, (await u.Get("/api/strategies")).GetArrayLength());
        // The rejected attempt makes the next one harder.
        f.Trainer.Skill = 5;
        Assert.Equal(0.025, (await Train(u)).GetProperty("report").GetProperty("requiredPValue").GetDouble(), 10);
    }

    [Fact] public async Task Results_cannot_be_rewritten_in_the_database()
    {
        var u = await f.NewOrg(); f.Trainer.Skill = 0;
        var id = Guid.Parse((await Train(u)).S("id"));
        await using var admin = new NpgsqlConnection(f.Admin);
        var org = await admin.QuerySingleAsync<Guid>("SELECT org_id FROM models WHERE id = @id", new { id });
        await using var c = new NpgsqlConnection(f.App);
        await c.OpenAsync(Ct);
        await c.ExecuteAsync("SELECT set_config('app.org_id', @org, false)", new { org = org.ToString() });
        foreach (var sql in new[] { "UPDATE models SET status = 'Passed' WHERE id = @id", "UPDATE models SET artifact = '{}' WHERE id = @id", "UPDATE models SET number = 9 WHERE id = @id", "DELETE FROM models WHERE id = @id" })
            await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(sql, new { id }));
        var forged = await Assert.ThrowsAsync<PostgresException>(() => admin.ExecuteAsync("""
            INSERT INTO models (id, org_id, number, kind, symbol, granularity, horizon, bars, status, report, artifact, data_sha256, created_by)
            SELECT gen_random_uuid(), org_id, 99, kind, symbol, granularity, horizon, bars, 'Passed', report, artifact, data_sha256, created_by FROM models WHERE id = @id
            """, new { id }));
        Assert.Equal(PostgresErrorCodes.CheckViolation, forged.SqlState);
        await c.ExecuteAsync("SELECT set_config('app.org_id', '', false)");
    }

    [Fact] public async Task Trainer_outage_is_reported_and_leaves_nothing_behind()
    {
        var u = await f.NewOrg(); f.Trainer.Down = true;
        await u.Fails(503, u.Http.PostAsJsonAsync("/api/models", Request), "TRAINER_UNAVAILABLE");
        Assert.Equal(0, (await u.Get("/api/models")).GetArrayLength());
    }

    [Fact] public async Task One_training_at_a_time_and_a_failure_is_recorded()
    {
        var u = await f.NewOrg();
        var gate = new TaskCompletionSource(); f.Trainer.Hold = gate.Task;
        var id = (await u.Post("/api/models", Request)).S("id");
        await u.Fails(409, u.Http.PostAsJsonAsync("/api/models", Request), "TRAINING_RUNNING");
        Assert.Equal("Training", (await u.Get($"/api/models/{id}")).S("status"));
        gate.SetException(new ApiError(503, "TRAINER_UNAVAILABLE", "The model trainer is not responding."));
        var m = await Finished(u, id);
        Assert.Equal("Error", m.S("status")); Assert.Contains("not responding", m.S("error"));
        // An attempt without a score is not evidence, so it does not count.
        f.Trainer.Hold = Task.CompletedTask;
        Assert.Equal(1, (await Train(u)).GetProperty("report").GetProperty("attempt").GetInt32());
    }

    [Fact] public async Task Training_cut_off_by_a_restart_is_closed()
    {
        var u = await f.NewOrg(); f.Trainer.Skill = 0;
        var done = Guid.Parse((await Train(u)).S("id"));
        await using (var c = new NpgsqlConnection(f.Admin)) await c.ExecuteAsync("INSERT INTO models (id, org_id, number, kind, symbol, granularity, horizon, bars, created_by) SELECT gen_random_uuid(), org_id, 2, kind, symbol, granularity, horizon, bars, created_by FROM models WHERE id = @done", new { done });
        var row = (await u.Get("/api/models"))[0];
        Assert.Equal("Error", row.S("status")); Assert.Contains("interrupted", row.S("error"));
    }

    [Fact] public async Task Tenants_and_roles_are_separated()
    {
        var a = await f.NewOrg(); var b = await f.NewOrg(); var viewer = await f.Join(a, "viewer"); var analyst = await f.Join(a, "analyst");
        var id = (await Train(analyst)).S("id");
        Assert.Equal("Passed", (await viewer.Get($"/api/models/{id}")).S("status"));
        Assert.Equal(0, (await b.Get("/api/models")).GetArrayLength());
        await b.Fails(404, b.Http.GetAsync($"/api/models/{id}"));
        await b.Fails(409, b.Http.PostAsJsonAsync($"/api/models/{id}/strategy", new { name = "Stolen" }), "MODEL_NOT_APPROVED");
        await b.Fails(409, b.Http.PostAsJsonAsync($"/api/models/{id}/retire", new { }));
        await viewer.Fails(403, viewer.Http.PostAsJsonAsync("/api/models", Request));
        await viewer.Fails(403, viewer.Http.PostAsJsonAsync($"/api/models/{id}/retire", new { }));
        foreach (var bad in new object[] { new { symbol = "X", granularity = 3600, kind = "Logistic" }, new { symbol = "BTC-USD", granularity = 3600, kind = "Logistic", horizon = 2 }, new { symbol = "BTC-USD", granularity = 3600, kind = "Logistic", bars = 50000 } })
            await a.Fails(400, a.Http.PostAsJsonAsync("/api/models", bad));
    }
}
