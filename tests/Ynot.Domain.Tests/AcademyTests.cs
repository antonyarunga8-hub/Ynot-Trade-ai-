using System.Globalization;
using System.Text.RegularExpressions;
using Ynot.Domain;

public class AcademyTests
{
    static string Text(string lesson)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ynot.slnx"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "docs", "academy", lesson + ".md")).ReplaceLineEndings("\n");
    }

    [Fact] public void Every_check_is_complete_and_points_to_real_sections()
    {
        foreach (var lesson in Academy.Lessons)
        {
            var text = Text(lesson);
            for (var seed = 0; seed < 300; seed++)
            {
                var questions = Academy.Questions(lesson, seed);
                Assert.Equal(Academy.QuestionsPerCheck, questions.Count);
                Assert.Equal(questions.Count, questions.Select(q => q.Text).Distinct().Count());
                foreach (var q in questions)
                {
                    Assert.Contains($"\n## {q.Section}\n", text);
                    Assert.NotEmpty(q.Explanation);
                    Assert.True(q.IsRight(q.Answer));
                    if (q.Options is null) { Assert.NotNull(q.Unit); Assert.False(q.IsRight(q.Answer + q.Tolerance * 1.5m)); continue; }
                    Assert.InRange(q.Answer, 0, q.Options.Count - 1);
                    Assert.Equal(q.Options.Count, q.Options.Distinct().Count());
                }
            }
        }
    }

    /// <summary>Solves each calculation from the question text alone, with separate code.</summary>
    [Fact] public void Calculated_answers_match_what_the_question_asks()
    {
        var solvers = new (string Starts, Func<double[], double> Solve)[]
        {
            ("The bid is", n => 100 - n[0] / n[1] * 100),
            ("The fee is", n => n.Length == 3 ? (n[1] + n[2]) * n[0] / 100 : BreakEven(n[0] / 100)),
            ("An account loses", n => 100 / (100 - n[0]) * 100 - 100),
            ("An account started", n => 100 - n[2] / n[1] * 100),
            ("An account of", n => n[0] * Math.Pow(1 - n[1] / 100, n[2])),
            ("Your account is worth", n => n[0] / 100 * n[1]),
            ("You may lose", n => n.Length == 3 ? n[0] / (n[1] - n[2]) : n[0] / (n[1] / 100)),
        };
        // Finds the break-even by search instead of the formula.
        static double BreakEven(double fee) { double lo = 0, hi = 1; for (var i = 0; i < 60; i++) { var m = (lo + hi) / 2; if ((1 + m) * (1 - fee) < 1 + fee) lo = m; else hi = m; } return lo * 100; }
        var used = new HashSet<string>();
        foreach (var lesson in Academy.Lessons)
            for (var seed = 0; seed < 300; seed++)
                foreach (var q in Academy.Questions(lesson, seed).Where(q => q.Options is null))
                {
                    var numbers = Regex.Matches(q.Text, @"\d[\d,]*(\.\d+)?").Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToArray();
                    var (starts, solve) = solvers.Single(s => q.Text.StartsWith(s.Starts));
                    used.Add(starts);
                    // A learner who rounds as the question asks must be marked right.
                    var digits = q.Text.Contains("whole number") ? 0 : q.Text.Contains("one decimal") ? 1 : 2;
                    Assert.True(q.IsRight((decimal)Math.Round(solve(numbers), digits)), $"{q.Text} {solve(numbers)} against {q.Answer}");
                }
        Assert.Equal(solvers.Length, used.Count);
    }

    [Fact] public void A_new_attempt_changes_the_numbers_and_the_same_attempt_does_not()
    {
        static string All(int seed) => string.Join("|", Academy.Questions("position-sizing", seed).Select(q => q.Text + q.Answer));
        Assert.Equal(All(7), All(7));
        Assert.True(Enumerable.Range(0, 20).Select(All).Distinct().Count() > 15);
    }

    static (Trade, bool) T(int minute, Side side, decimal quantity, decimal price, decimal fee, bool mine = true, string symbol = "BTC-USD") =>
        (new(DateTimeOffset.UnixEpoch.AddMinutes(minute), symbol, side, quantity, price, fee), mine);

    [Fact] public void The_practical_is_marked_from_the_latest_finished_trade()
    {
        var trip = Practical.Latest(10_000, [T(0, Side.Buy, 1, 500, 3), T(1, Side.Sell, 1, 400, 2.4m), T(2, Side.Buy, 9.8m, 100, 5.88m), T(3, Side.Sell, 9.8m, 99, 5.82m)])!;
        Assert.Equal(9_894.6m, trip.AccountValue);
        Assert.All(Practical.Mark(trip, 11.70m, -9.80m), c => Assert.True(c.Passed, c.Name));
        Assert.Equal(["Position size", "Result from the price alone"], Practical.Mark(trip, 5.88m, -9.80m).Where(c => c.Passed).Select(c => c.Name));
        Assert.Equal(["Position size", "Fees"], Practical.Mark(trip, 11.70m, 9.80m).Where(c => c.Passed).Select(c => c.Name));
        var small = Practical.Latest(10_000, [T(0, Side.Buy, 1, 100, 0), T(1, Side.Sell, 1, 100, 0)])!;
        Assert.False(Practical.Mark(small, 0, 0)[0].Passed);
        var large = Practical.Latest(10_000, [T(0, Side.Buy, 11, 100, 0), T(1, Side.Sell, 11, 100, 0)])!;
        Assert.False(Practical.Mark(large, 0, 0)[0].Passed);
    }

    [Fact] public void Trades_that_do_not_fit_the_exercise_do_not_count()
    {
        Assert.Null(Practical.Latest(10_000, []));
        Assert.Null(Practical.Latest(10_000, [T(0, Side.Buy, 1, 100, 0)]));
        Assert.Null(Practical.Latest(10_000, [T(0, Side.Buy, 2, 100, 0), T(1, Side.Sell, 1, 100, 0), T(2, Side.Sell, 1, 100, 0)]));
        Assert.Null(Practical.Latest(10_000, [T(0, Side.Buy, 1, 100, 0, symbol: "ETH-USD"), T(1, Side.Buy, 1, 100, 0), T(2, Side.Sell, 1, 100, 0)]));
        Assert.Null(Practical.Latest(10_000, [T(0, Side.Buy, 1, 100, 0, mine: false), T(1, Side.Sell, 1, 100, 0)]));
        Assert.Null(Practical.Latest(10_000, [T(0, Side.Buy, 1, 100, 0), T(1, Side.Sell, 1, 100, 0, mine: false)]));
    }
}
