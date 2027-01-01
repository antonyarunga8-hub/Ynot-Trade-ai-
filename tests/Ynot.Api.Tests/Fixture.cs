using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Ynot.Api;
using Ynot.Domain;

[assembly: AssemblyFixture(typeof(ApiFixture))]
// Some tests break the shared synthetic market on purpose, so all classes share one collection and run in sequence.

/// <summary>Synthetic prices for tests only. This class is not part of the shipped application.</summary>
public sealed class FakeMarket : IMarketData
{
    public readonly Dictionary<string, decimal> Ask = new() { ["BTC-USD"] = 100m, ["ETH-USD"] = 10m, ["SOL-USD"] = 1m };
    public TimeSpan Age = TimeSpan.Zero;
    public bool Down;
    /// <summary>Optional price path for one symbol. The default is a slow wave.</summary>
    public readonly Dictionary<string, Func<DateTimeOffset, decimal>> Path = [];
    public Func<DateTimeOffset, bool> Gap = _ => false;
    public int CandleCalls;
    public string Source => "synthetic-test-fixture";
    public DataStatus QuoteStatus => DataStatus.Synthetic;
    public ProviderStatus Status => new(Source, "Connected", null, null);
    public Task<Instrument> GetInstrument(string s, CancellationToken ct) => Task.FromResult(new Instrument(s, s[..3], "USD", 0.0001m, 0.01m, 1m, true));
    public Task<Quote> GetQuote(string s, CancellationToken ct) => Down
        ? Task.FromException<Quote>(new ApiError(503, "PROVIDER_UNAVAILABLE", "down"))
        : Task.FromResult(new Quote(s, Ask[s] * 0.99m, Ask[s], Ask[s], DateTimeOffset.UtcNow - Age, DateTimeOffset.UtcNow, Source, DataStatus.Synthetic));
    public Task<IReadOnlyList<Candle>> GetCandles(string s, int g, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        CandleCalls++;
        var list = new List<Candle>();
        for (var t = from; t < to; t = t.AddSeconds(g))
        {
            if (Gap(t)) continue;
            decimal P(long x) => 100 + Math.Round((decimal)(10 * Math.Sin(x / 12.0)), 4);
            var i = t.ToUnixTimeSeconds() / g;
            decimal o = P(i), c = P(i + 1);
            if (Path.TryGetValue(s, out var path)) (o, c) = (path(t), path(t));
            list.Add(new(t, o, Math.Max(o, c), Math.Min(o, c), c, 1));
        }
        return Task.FromResult<IReadOnlyList<Candle>>(list);
    }
}

/// <summary>Returns a fixed momentum model. Skill 0 makes it useless.</summary>
public sealed class FakeTrainer : ITrainer
{
    public double Skill = 5;
    public bool Down;
    public Task Hold = Task.CompletedTask;
    public Task<string> Versions(CancellationToken ct) => Down ? Task.FromException<string>(new ApiError(503, "TRAINER_UNAVAILABLE", "down")) : Task.FromResult("test trainer");
    public async Task<(ModelArtifact Model, double[] Probabilities)> Fit(ModelKind kind, double[][] rows, bool[] labels, double[][] probe, CancellationToken ct)
    {
        await Hold;
        var n = Features.Names.Length;
        var model = new ModelArtifact(ModelKind.Logistic, new double[n], [.. Enumerable.Repeat(1.0, n)], [Skill, .. new double[n - 1]], 0, []);
        return (model, [.. probe.Select(model.Probability)]);
    }
}

public sealed class TestClock : TimeProvider
{
    public TimeSpan Offset;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
}

public sealed class ApiFixture : IAsyncLifetime
{
    readonly string database = "ynot_test_" + Guid.NewGuid().ToString("N")[..12];
    string admin = "", migrator = "";
    WebApplicationFactory<Program> factory = null!;
    public string App { get; private set; } = "";
    /// <summary>Superuser connection to the temporary database, for arranging states the application cannot create.</summary>
    public string Admin { get; private set; } = "";
    public FakeMarket Market { get; } = new();
    public TestClock Clock { get; } = new();
    public FakeTrainer Trainer { get; } = new();
    public IServiceProvider Services => factory.Services;

    public async ValueTask InitializeAsync()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ynot.slnx"))) dir = dir.Parent;
        var config = new ConfigurationBuilder().AddJsonFile(Path.Combine(dir!.FullName, ".local", "appsettings.json"), optional: true).AddEnvironmentVariables().Build();
        string Conn(string name, string? db = null)
        {
            var b = new NpgsqlConnectionStringBuilder(config.GetConnectionString(name) ?? throw new InvalidOperationException($"ConnectionStrings:{name} is missing. Run scripts/dev-db.ps1 start."));
            if (db is not null) b.Database = db;
            b.Pooling = name == "App";
            return b.ToString();
        }
        (admin, Admin, migrator, App) = (Conn("TestAdmin"), Conn("TestAdmin", database), Conn("Migrator", database), Conn("App", database));
        await using (var c = new NpgsqlConnection(admin)) await c.ExecuteAsync($"CREATE DATABASE {database} OWNER ynot_owner");
        await Migrator.Run(migrator, NullLogger.Instance);
        await Migrator.Run(migrator, NullLogger.Instance); // running again must change nothing
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:App", App);
            b.UseSetting("RateLimits:AuthPerMinute", "100000");
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<IMarketData>(Market);
                s.AddSingleton<TimeProvider>(Clock);
                s.AddSingleton<ITrainer>(Trainer);
                // Tests run the background services by hand, so they never race them.
                foreach (var type in new[] { typeof(PaperMonitor), typeof(BotRunner) })
                    s.Remove(s.Single(x => x.ServiceType == typeof(IHostedService) && x.ImplementationFactory?.Method.ReturnType == type));
            });
        });
        _ = factory.Server;
    }

    public async ValueTask DisposeAsync()
    {
        await factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(admin);
        await c.ExecuteAsync($"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
    }

    public HttpClient Anonymous(bool csrf = true)
    {
        var client = factory.CreateClient(new() { BaseAddress = new("https://localhost") });
        if (csrf) client.DefaultRequestHeaders.Add("X-Ynot-Request", "1");
        return client;
    }

    public async Task<User> NewOrg(string? name = null)
    {
        var user = new User(Anonymous(), $"{Guid.NewGuid():N}@example.test");
        await user.Ok(user.Http.PostAsJsonAsync("/api/auth/register", new { user.Email, User.Password, organizationName = name ?? "Test org" }));
        return user;
    }

    public async Task<User> Join(User owner, string role)
    {
        var user = new User(Anonymous(), $"{Guid.NewGuid():N}@example.test");
        var invitation = await owner.Post("/api/invitations", new { user.Email, role });
        await user.Ok(user.Http.PostAsJsonAsync("/api/auth/register", new { user.Email, User.Password, invitationToken = invitation.GetProperty("token").GetString() }));
        return user;
    }
}

public sealed record User(HttpClient Http, string Email)
{
    public static readonly string Password = "test-only-" + Guid.NewGuid().ToString("N");

    public async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var r = await call;
        var body = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {body}");
        return body == "" ? default : JsonDocument.Parse(body).RootElement;
    }
    public Task<JsonElement> Get(string url) => Ok(Http.GetAsync(url));
    public Task<JsonElement> Post(string url, object body) => Ok(Http.PostAsJsonAsync(url, body));
    public Task<JsonElement> Put(string url, object body) => Ok(Http.PutAsJsonAsync(url, body));
    public async Task Fails(int status, Task<HttpResponseMessage> call, string? code = null)
    {
        var r = await call;
        var body = await r.Content.ReadAsStringAsync();
        Assert.True((int)r.StatusCode == status, $"Expected {status}, got {(int)r.StatusCode}: {body}");
        if (code is not null) Assert.Equal(code, JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
    }
    public async Task<string> NewAccount(decimal cash = 10_000) => (await Post("/api/paper/accounts", new { name = "Main", startingCash = cash })).GetProperty("id").GetString()!;
    public Task<JsonElement> Order(string account, string side, decimal quantity, decimal? limit = null, string? id = null, string symbol = "BTC-USD") =>
        Post($"/api/paper/accounts/{account}/orders", new { clientOrderId = id ?? Guid.NewGuid().ToString(), symbol, side, type = limit is null ? "Market" : "Limit", quantity, limitPrice = limit });
}
