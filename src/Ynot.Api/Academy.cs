using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Dapper;
using Npgsql;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record CheckRequest(int Attempt, int Version, decimal?[]? Answers);
public sealed record PracticalRequest(Guid AccountId, decimal? Fees, decimal? PriceResult);

/// <summary>A lesson text from docs/academy. Its level, length and version come from the line under the title.</summary>
public sealed partial record Lesson(string Slug, string Title, int Level, int Minutes, int Version, string Body)
{
    public static readonly IReadOnlyList<Lesson> All = [.. Academy.Lessons.Select(Load)];

    static Lesson Load(string slug)
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream($"academy/{slug}.md")!);
        var text = reader.ReadToEnd().ReplaceLineEndings("\n");
        var m = Head().Match(text);
        if (!m.Success) throw new InvalidOperationException($"docs/academy/{slug}.md does not start with a title and a details line.");
        int N(int group) => int.Parse(m.Groups[group].Value);
        return new(slug, m.Groups[1].Value, N(2), N(3), N(4), text);
    }

    [GeneratedRegex(@"\A# (.+)\n\n\*Level (\d) topics\. About (\d+) minutes\. Version (\d+)\. Last checked .+\.\*\n")]
    private static partial Regex Head();
}

public sealed class AcademyService(Db db)
{
    const string PracticalItem = "practical";
    sealed record Row(string Item, int Attempt, int Score, int Total, bool Passed, string[] Revise, DateTime CreatedAt);

    // Row-level security limits this to the learner's own attempts.
    static async Task<ILookup<string, Row>> Attempts(NpgsqlConnection c) =>
        (await c.QueryAsync<(string Item, int Attempt, int Score, int Total, bool Passed, string[] Revise, DateTime At)>("SELECT item, attempt, score, total, passed, revise, created_at FROM academy_attempts ORDER BY id DESC"))
        .Select(x => new Row(x.Item, x.Attempt, x.Score, x.Total, x.Passed, x.Revise, x.At)).ToLookup(x => x.Item);

    /// <summary>A check opens when the one before it is passed. The practical comes last.</summary>
    static bool Open(ILookup<string, Row> rows, string item)
    {
        var at = item == PracticalItem ? Academy.Lessons.Length : Array.IndexOf(Academy.Lessons, item);
        return at == 0 || rows[Academy.Lessons[at - 1]].Any(x => x.Passed);
    }
    static object Progress(ILookup<string, Row> rows, string item) => new
    {
        Status = rows[item].Any(x => x.Passed) ? "Passed" : Open(rows, item) ? "Open" : "Locked",
        Attempts = rows[item].Select(x => new { x.Attempt, x.Score, x.Total, x.Passed, At = x.CreatedAt }),
        Revise = rows[item].FirstOrDefault()?.Revise ?? [],
    };

    public Task<object> Overview(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var rows = await Attempts(c);
        return (object)new
        {
            Lessons = Lesson.All.Select(l => new { l.Slug, l.Title, l.Level, l.Minutes, Progress = Progress(rows, l.Slug) }),
            Practical = Progress(rows, PracticalItem),
        };
    }, ct);

    static Lesson Find(string slug) => Lesson.All.FirstOrDefault(l => l.Slug == slug) ?? throw ApiError.NotFound("Lesson");

    /// <summary>The same learner, lesson and attempt always give the same questions, so they can be marked without storing them.</summary>
    public static IReadOnlyList<Question> Questions(Actor a, Lesson l, int attempt) => Academy.Questions(l.Slug,
        BinaryPrimitives.ReadInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes($"{a.OrgId}:{a.UserId}:{l.Slug}:{l.Version}:{attempt}"))));

    public Task<object> Get(Actor a, string slug, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var l = Find(slug);
        var rows = await Attempts(c);
        var open = Open(rows, slug);
        var attempt = rows[slug].Count() + 1;
        // Reading is always allowed. Answers and explanations are sent only after marking.
        return (object)new
        {
            l.Slug, l.Title, l.Version, l.Body, Attempt = attempt, Academy.PassMark, Progress = Progress(rows, slug),
            Questions = open ? Questions(a, l, attempt).Select(q => new { q.Text, q.Options, q.Unit }) : null,
        };
    }, ct);

    public Task<object> Check(Actor a, string slug, CheckRequest r, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var l = Find(slug);
        var rows = await Attempts(c);
        if (!Open(rows, slug)) throw new ApiError(409, "LESSON_LOCKED", "Pass the check of the lesson before this one first.");
        var attempt = rows[slug].Count() + 1;
        if (r.Attempt != attempt || r.Version != l.Version) throw new ApiError(409, "CHECK_OUT_OF_DATE", "These questions were already marked or have changed. Reload the page for new ones.");
        var questions = Questions(a, l, attempt);
        if (r.Answers is null || r.Answers.Length != questions.Count || r.Answers.Any(x => x is null)) throw ApiError.Invalid("Answer every question.");
        if (r.Answers.Any(x => Math.Abs(x!.Value) > 1_000_000_000)) throw ApiError.Invalid("An answer is too large.");
        var right = questions.Select((q, i) => q.IsRight(r.Answers[i]!.Value)).ToArray();
        var (score, revise) = (right.Count(x => x), questions.Where((_, i) => !right[i]).Select(q => q.Section).Distinct().ToArray());
        await Save(c, a, slug, l.Version, attempt, score, questions.Count, score >= Academy.PassMark, revise, r.Answers);
        return (object)new
        {
            Score = score, Total = questions.Count, Passed = score >= Academy.PassMark, Revise = revise,
            Results = questions.Select((q, i) => new { Right = right[i], q.Explanation, q.Section }),
        };
    }, ct);

    static async Task Save(NpgsqlConnection c, Actor a, string item, int version, int attempt, int score, int total, bool passed, string[] revise, object answers)
    {
        var saved = await c.ExecuteAsync("""
            INSERT INTO academy_attempts (org_id, user_id, item, version, attempt, score, total, passed, revise, answers)
            VALUES (@OrgId, @UserId, @item, @version, @attempt, @score, @total, @passed, @revise, @answers::jsonb) ON CONFLICT (org_id, user_id, item, attempt) DO NOTHING
            """, new { a.OrgId, a.UserId, item, version, attempt, score, total, passed, revise, answers = Json.Write(answers) });
        if (saved == 0) throw new ApiError(409, "CHECK_OUT_OF_DATE", "This attempt was already marked. Reload the page.");
    }

    public Task<object> GetPractical(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var accounts = await c.QueryAsync<(Guid Id, string Name)>("SELECT id, name FROM paper_accounts p WHERE NOT EXISTS (SELECT 1 FROM bots b WHERE b.account_id = p.id) ORDER BY created_at");
        return (object)new { Progress = Progress(await Attempts(c), PracticalItem), Accounts = accounts.Select(x => new { x.Id, x.Name }), Practical.RiskPct, Practical.StopPct };
    }, ct);

    public Task<object> CheckPractical(Actor a, PracticalRequest r, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var rows = await Attempts(c);
        if (!Open(rows, PracticalItem)) throw new ApiError(409, "LESSON_LOCKED", "Pass all four lesson checks first.");
        if (r.Fees is null || r.PriceResult is null) throw ApiError.Invalid("Enter both figures.");
        var cash = await c.QuerySingleOrDefaultAsync<decimal?>("SELECT starting_cash FROM paper_accounts p WHERE id = @AccountId AND NOT EXISTS (SELECT 1 FROM bots b WHERE b.account_id = p.id)", r)
            ?? throw ApiError.NotFound("Paper account");
        var trades = (await c.QueryAsync<(DateTime At, string Symbol, string Side, decimal Quantity, decimal Price, decimal Fee, Guid By)>("""
            SELECT e.executed_at, e.symbol, e.side, e.quantity, e.price, e.fee, o.created_by FROM executions e JOIN orders o ON o.id = e.order_id
            WHERE e.account_id = @AccountId ORDER BY e.executed_at, e.id
            """, r)).Select(x => (new Trade(new(x.At), x.Symbol, Enum.Parse<Side>(x.Side), x.Quantity, x.Price, x.Fee), x.By == a.UserId)).ToList();
        var trip = Practical.Latest(cash, trades) ?? throw new ApiError(409, "NO_ROUND_TRIP",
            "No finished trade of yours was found in this account. Start with no open positions, buy once, then sell the whole quantity in one order.");
        var checks = Practical.Mark(trip, r.Fees.Value, r.PriceResult.Value);
        var score = checks.Count(x => x.Passed);
        await Save(c, a, PracticalItem, 1, rows[PracticalItem].Count() + 1, score, checks.Count, score == checks.Count, [], r);
        return (object)new { Passed = score == checks.Count, trip.Buy.Symbol, trip.Buy.Quantity, SoldAt = trip.Sell.At, Checks = checks };
    }, ct);
}
