using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Npgsql;
using Ynot.Api;
using Ynot.Domain;

[Collection("api")]
public class AcademyTests(ApiFixture f)
{
    async Task<Actor> ActorOf(User u)
    {
        await using var c = new NpgsqlConnection(f.Admin);
        var (user, org) = await c.QuerySingleAsync<(Guid, Guid)>("SELECT u.id, m.org_id FROM users u JOIN memberships m ON m.user_id = u.id WHERE u.email = @Email", u);
        return new(user, org, "");
    }
    /// <summary>Right answers for the open attempt, with the first ones made wrong on request.</summary>
    async Task<object> Answers(User u, string slug, int wrong = 0)
    {
        var page = await u.Get($"/api/academy/lessons/{slug}");
        var (attempt, version) = (page.GetProperty("attempt").GetInt32(), page.GetProperty("version").GetInt32());
        var questions = AcademyService.Questions(await ActorOf(u), Lesson.All.Single(l => l.Slug == slug), attempt);
        Assert.Equal(questions.Select(q => q.Text), page.GetProperty("questions").EnumerateArray().Select(q => q.S("text")));
        return new { attempt, version, answers = questions.Select((q, i) => i >= wrong ? q.Answer : q.Options is null ? q.Answer + 50 : (q.Answer + 1) % q.Options.Count).ToArray() };
    }
    async Task<JsonElement> Take(User u, string slug, int wrong = 0) => await u.Post($"/api/academy/lessons/{slug}/check", await Answers(u, slug, wrong));
    static async Task<string[]> Status(User u)
    {
        var o = await u.Get("/api/academy");
        return [.. o.GetProperty("lessons").EnumerateArray().Select(l => l.GetProperty("progress").S("status")), o.GetProperty("practical").S("status")];
    }

    [Fact] public async Task Checks_open_in_order_and_only_after_a_pass()
    {
        var u = await f.NewOrg();
        Assert.Equal(["Open", "Locked", "Locked", "Locked", "Locked"], await Status(u));
        // A locked lesson can be read, but its questions stay hidden and cannot be answered.
        var locked = await u.Get("/api/academy/lessons/trading-costs");
        Assert.Contains("## Break-even", locked.S("body"));
        Assert.Equal(JsonValueKind.Null, locked.GetProperty("questions").ValueKind);
        await u.Fails(409, u.Http.PostAsJsonAsync("/api/academy/lessons/trading-costs/check", new { attempt = 1, version = 1, answers = new decimal[5] }), "LESSON_LOCKED");

        var failed = await Take(u, "before-you-trade", wrong: 2);
        Assert.False(failed.GetProperty("passed").GetBoolean());
        Assert.Equal(3, failed.GetProperty("score").GetInt32());
        Assert.NotEmpty(failed.GetProperty("revise").EnumerateArray());
        Assert.Equal("Locked", (await Status(u))[1]);
        var first = (await u.Get("/api/academy")).GetProperty("lessons")[0].GetProperty("progress");
        Assert.Equal(failed.GetProperty("revise").ToString(), first.GetProperty("revise").ToString());

        Assert.True((await Take(u, "before-you-trade", wrong: 1)).GetProperty("passed").GetBoolean());
        Assert.Equal(["Passed", "Open", "Locked", "Locked", "Locked"], await Status(u));
        // Practising again and failing does not take the pass away.
        Assert.False((await Take(u, "before-you-trade", wrong: 5)).GetProperty("passed").GetBoolean());
        Assert.Equal(["Passed", "Open", "Locked", "Locked", "Locked"], await Status(u));
    }

    [Fact] public async Task Questions_come_without_answers_and_each_attempt_counts_once()
    {
        var u = await f.NewOrg();
        var page = (await u.Get("/api/academy/lessons/before-you-trade")).GetProperty("questions")[0];
        Assert.Equal(["text", "options", "unit"], page.EnumerateObject().Select(p => p.Name));

        const string url = "/api/academy/lessons/before-you-trade/check";
        await u.Fails(400, u.Http.PostAsJsonAsync(url, new { attempt = 1, version = 1, answers = new decimal?[] { 0, 1, null, 0, 0 } }), "INVALID_REQUEST");
        await u.Fails(400, u.Http.PostAsJsonAsync(url, new { attempt = 1, version = 1, answers = new decimal[4] }), "INVALID_REQUEST");
        await u.Fails(409, u.Http.PostAsJsonAsync(url, new { attempt = 1, version = 99, answers = new decimal[5] }), "CHECK_OUT_OF_DATE");
        await u.Fails(404, u.Http.PostAsJsonAsync("/api/academy/lessons/nope/check", new { attempt = 1, version = 1, answers = new decimal[5] }));

        // The same answers sent several times at once are marked once. Reading the explanations first does not help either.
        var body = await Answers(u, "before-you-trade", wrong: 3);
        var codes = (await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => u.Http.PostAsJsonAsync(url, body)))).Select(r => (int)r.StatusCode).Order().ToArray();
        Assert.Equal([200, 409, 409, 409, 409, 409], codes);
        Assert.Single((await u.Get("/api/academy/lessons/before-you-trade")).GetProperty("progress").GetProperty("attempts").EnumerateArray());
    }

    [Fact] public async Task Progress_is_private_and_cannot_be_rewritten()
    {
        var owner = await f.NewOrg();
        var viewer = await f.Join(owner, "viewer");
        Assert.True((await Take(viewer, "before-you-trade")).GetProperty("passed").GetBoolean());
        Assert.Equal("Passed", (await Status(viewer))[0]);
        Assert.Equal("Open", (await Status(owner))[0]);
        await viewer.Fails(403, viewer.Http.PostAsJsonAsync("/api/academy/practical", new { accountId = Guid.NewGuid(), fees = 1, priceResult = 1 }));

        var (v, o) = (await ActorOf(viewer), await ActorOf(owner));
        await using var c = new NpgsqlConnection(f.App);
        await c.OpenAsync();
        await c.ExecuteAsync("SELECT set_config('app.org_id', @org, false), set_config('app.user_id', @user, false)", new { org = o.OrgId.ToString(), user = o.UserId.ToString() });
        Assert.Equal(0, await c.QuerySingleAsync<int>("SELECT count(*)::int FROM academy_attempts"));
        await c.ExecuteAsync("SELECT set_config('app.user_id', @user, false)", new { user = v.UserId.ToString() });
        Assert.Equal(1, await c.QuerySingleAsync<int>("SELECT count(*)::int FROM academy_attempts"));
        foreach (var sql in new[] { "UPDATE academy_attempts SET passed = true", "DELETE FROM academy_attempts" })
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(sql))).SqlState);
    }

    [Fact] public async Task The_practical_is_marked_from_real_paper_orders()
    {
        var u = await f.NewOrg();
        var account = await u.NewAccount();
        Task<HttpResponseMessage> Send(decimal fees, decimal result, string? id = null) => u.Http.PostAsJsonAsync("/api/academy/practical", new { accountId = id ?? account, fees, priceResult = result });
        await u.Fails(409, Send(1, 1), "LESSON_LOCKED");
        foreach (var slug in Academy.Lessons) Assert.True((await Take(u, slug)).GetProperty("passed").GetBoolean());
        await u.Fails(409, Send(1, 1), "NO_ROUND_TRIP");

        await u.Order(account, "Buy", 9.9m);
        await u.Fails(409, Send(1, 1), "NO_ROUND_TRIP");
        await u.Order(account, "Sell", 9.9m);
        var orders = (await u.Get($"/api/paper/accounts/{account}/orders")).EnumerateArray().ToList();
        // Worked out as a learner would, from the two decimals the page shows.
        decimal D(int i, string name) => Math.Round(orders[i].GetProperty(name).GetDecimal(), 2);
        var (fees, price) = (D(0, "fee") + D(1, "fee"), (D(0, "fillPrice") - D(1, "fillPrice")) * 9.9m);

        var wrong = await u.Ok(Send(fees, -price));
        Assert.False(wrong.GetProperty("passed").GetBoolean());
        Assert.Equal([true, true, false], wrong.GetProperty("checks").EnumerateArray().Select(x => x.GetProperty("passed").GetBoolean()));
        Assert.True((await u.Ok(Send(fees, price))).GetProperty("passed").GetBoolean());
        Assert.Equal(["Passed", "Passed", "Passed", "Passed", "Passed"], await Status(u));

        // A colleague cannot hand in someone else's trade.
        var colleague = await f.Join(u, "trader");
        foreach (var slug in Academy.Lessons) await Take(colleague, slug);
        await colleague.Fails(409, colleague.Http.PostAsJsonAsync("/api/academy/practical", new { accountId = account, fees, priceResult = price }), "NO_ROUND_TRIP");

        // A bot's account is not offered and not accepted.
        await u.Post("/api/strategies", new { name = "S", spec = new { kind = "SmaCross", fast = 5, slow = 20 } });
        var version = (await u.Get("/api/strategies"))[0].GetProperty("versions")[0].S("id");
        await u.Post("/api/bots", new { name = "B", strategyVersionId = version, symbol = "ETH-USD", granularity = 3600, startingCash = 1_000, allocationPct = 95 });
        await u.Fails(404, Send(fees, price, (await u.Get("/api/bots"))[0].S("accountId")), "NOT_FOUND");
        Assert.Equal([account], (await u.Get("/api/academy/practical")).GetProperty("accounts").EnumerateArray().Select(x => x.S("id")));

        // Another organization's account cannot be used.
        await u.Fails(404, Send(fees, price, await (await f.NewOrg()).NewAccount()), "NOT_FOUND");
    }
}
