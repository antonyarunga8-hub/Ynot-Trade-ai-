using System.Security.Claims;
using System.Threading.RateLimiting;
using Dapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;
using Ynot.Api;
using Ynot.Domain;

DefaultTypeMap.MatchNamesWithUnderscores = true;
var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
    builder.Configuration.AddJsonFile(Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "../../.local/appsettings.json")), optional: true)
        .AddEnvironmentVariables(); // added again so the environment still wins over the local file

var services = builder.Services;
services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
services.AddSingleton(sp => NpgsqlDataSource.Create(sp.GetRequiredService<IConfiguration>().GetConnectionString("App")
    ?? throw new InvalidOperationException("ConnectionStrings:App is not set. For development run scripts/dev-db.ps1 start.")));
services.AddSingleton<Db>().AddSingleton<AuthService>().AddSingleton<CandleStore>().AddSingleton<TradingService>().AddSingleton<BacktestService>();
services.AddSingleton(new MarketOptions(["BTC-USD", "ETH-USD", "SOL-USD"]));
services.AddHttpClient("coinbase", c =>
{
    c.BaseAddress = new("https://api.exchange.coinbase.com/");
    c.Timeout = TimeSpan.FromSeconds(30); // history can be slow; quotes have a shorter limit of their own
    c.DefaultRequestHeaders.UserAgent.ParseAdd("market-data-client/1.0");
});
services.AddSingleton<IMarketData>(sp => new CoinbaseMarketData(sp.GetRequiredService<IHttpClientFactory>().CreateClient("coinbase"), sp.GetRequiredService<ILogger<CoinbaseMarketData>>()));
services.AddSingleton<PaperMonitor>();
services.AddHostedService(sp => sp.GetRequiredService<PaperMonitor>());
services.AddSingleton(TimeProvider.System).AddSingleton<BotService>().AddSingleton<AlertService>().AddSingleton<HistoryService>().AddSingleton<AcademyService>().AddSingleton<BotRunner>();
services.AddHostedService(sp => sp.GetRequiredService<BotRunner>());
services.AddHttpClient("trainer", c =>
{
    c.BaseAddress = new(builder.Configuration["Trainer:Url"] ?? "http://127.0.0.1:8090/");
    c.Timeout = TimeSpan.FromMinutes(5);
});
services.AddSingleton<ITrainer>(sp => new HttpTrainer(sp.GetRequiredService<IHttpClientFactory>().CreateClient("trainer"))).AddSingleton<ModelService>();
services.AddOpenApi();
services.AddAuthentication(SessionHandler.SchemeName).AddScheme<AuthenticationSchemeOptions, SessionHandler>(SessionHandler.SchemeName, null);
services.AddAuthorization(o =>
{
    // Every endpoint needs a signed-in user unless it opts out explicitly.
    o.FallbackPolicy = o.DefaultPolicy;
    foreach (var permission in Permissions.All)
        o.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireAssertion(x => Permissions.For(x.User.FindFirstValue("role") ?? "").Contains(permission)));
});
services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (x, ct) => await x.HttpContext.Response.WriteAsJsonAsync(new { code = "RATE_LIMITED", message = "Too many requests. Wait a minute and try again." }, ct);
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(x =>
        RateLimitPartition.GetFixedWindowLimiter(x.User.FindFirstValue("sub") ?? $"ip:{x.Connection.RemoteIpAddress}", _ => new() { PermitLimit = 300, Window = TimeSpan.FromMinutes(1) }));
    var authLimit = builder.Configuration.GetValue("RateLimits:AuthPerMinute", 20);
    o.AddPolicy("auth", x => RateLimitPartition.GetFixedWindowLimiter($"{x.Connection.RemoteIpAddress}", _ => new() { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (app.Configuration.GetConnectionString("Migrator") is { Length: > 0 } migrator && (app.Environment.IsDevelopment() || args.Contains("--migrate")))
    await Migrator.Run(migrator, app.Logger);
if (args.Contains("--migrate")) return;

app.UseExceptionHandler(e => e.Run(async x =>
{
    var error = x.Features.Get<IExceptionHandlerFeature>()?.Error;
    var known = error as ApiError ?? (error is BadHttpRequestException ? ApiError.Invalid("The request could not be read.") : null);
    x.Response.StatusCode = known?.Status ?? 500;
    await x.Response.WriteAsJsonAsync(new { code = known?.Code ?? "INTERNAL_ERROR", message = known?.Message ?? "Something went wrong on our side. Nothing was changed.", traceId = x.TraceIdentifier });
}));
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.Use(async (x, next) =>
{
    x.Response.Headers.XContentTypeOptions = "nosniff";
    x.Response.Headers.CacheControl = "no-store";
    // A cross-site form cannot set this header. It backs up the SameSite=Strict cookie.
    if (!HttpMethods.IsGet(x.Request.Method) && !HttpMethods.IsHead(x.Request.Method) && x.Request.Headers["X-Ynot-Request"] != "1")
        throw new ApiError(403, "CSRF_HEADER_MISSING", "The X-Ynot-Request header is required.");
    await next();
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health/ready", async (Db db, CancellationToken ct) =>
{
    try { await db.Shared(c => c.ExecuteScalarAsync<int>("SELECT 1"), ct); return Results.Ok(new { status = "ready" }); }
    catch (NpgsqlException) { return Results.Json(new { status = "database unavailable" }, statusCode: 503); }
}).AllowAnonymous();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

var api = app.MapGroup("/api");
var auth = api.MapGroup("/auth").RequireRateLimiting("auth");
void SetCookie(HttpContext x, string token) => x.Response.Cookies.Append(SessionHandler.Cookie, token, new()
{
    HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = !app.Environment.IsDevelopment(), MaxAge = AuthService.SessionLifetime, Path = "/",
});
auth.MapPost("/register", async (RegisterRequest r, AuthService s, HttpContext x, CancellationToken ct) => { SetCookie(x, await s.Register(r, ct)); return Results.NoContent(); }).AllowAnonymous();
auth.MapPost("/login", async (LoginRequest r, AuthService s, HttpContext x, CancellationToken ct) => { SetCookie(x, await s.Login(r, ct)); return Results.NoContent(); }).AllowAnonymous();
auth.MapPost("/logout", async (AuthService s, HttpContext x, CancellationToken ct) =>
{
    if (x.Request.Cookies[SessionHandler.Cookie] is { } token) await s.Logout(token, ct);
    x.Response.Cookies.Delete(SessionHandler.Cookie);
    return Results.NoContent();
}).AllowAnonymous();

api.MapGet("/me", (ClaimsPrincipal p, Db db, CancellationToken ct) =>
{
    var a = p.Actor();
    return db.Tenant(a.OrgId, a.UserId, async c =>
    {
        var (email, organization) = await c.QuerySingleAsync<(string, string)>("SELECT u.email, o.name FROM users u, organizations o WHERE u.id = @UserId AND o.id = @OrgId", a);
        return new { email, organization, a.Role, permissions = Permissions.For(a.Role) };
    }, ct);
});
api.MapGet("/members", (ClaimsPrincipal p, Db db, CancellationToken ct) =>
{
    var a = p.Actor();
    return db.Tenant(a.OrgId, a.UserId, async c => (await c.QueryAsync<(string Email, string Role, DateTime Joined)>(
        "SELECT u.email, m.role, m.created_at FROM memberships m JOIN users u ON u.id = m.user_id WHERE m.org_id = @OrgId ORDER BY m.created_at", a))
        .Select(m => new { m.Email, m.Role, m.Joined }), ct);
}).RequireAuthorization(Permissions.ManageOrg);
api.MapPost("/invitations", (InviteRequest r, ClaimsPrincipal p, AuthService s, CancellationToken ct) => s.Invite(p.Actor(), r, ct)).RequireAuthorization(Permissions.ManageOrg);
api.MapGet("/audit", (ClaimsPrincipal p, Db db, CancellationToken ct) =>
{
    var a = p.Actor();
    return db.Tenant(a.OrgId, a.UserId, async c => (await c.QueryAsync<(long Id, string Action, string? Subject, string Detail, DateTime At, string? Email)>("""
        SELECT l.id, l.action, l.subject, l.detail::text, l.created_at, u.email FROM audit_log l LEFT JOIN users u ON u.id = l.user_id ORDER BY l.id DESC LIMIT 200
        """)).Select(l => new { l.Id, l.Action, l.Subject, Detail = Json.Read<System.Text.Json.JsonElement>(l.Detail), l.At, Actor = l.Email ?? "System" }), ct);
}).RequireAuthorization(Permissions.ReadAudit);

string Known(string symbol, MarketOptions o) => o.Symbols.Contains(symbol) ? symbol : throw ApiError.NotFound("Instrument");
api.MapGet("/market/status", (IMarketData m) => m.Status);
api.MapGet("/market/instruments", async (IMarketData m, MarketOptions o, CancellationToken ct) => await Task.WhenAll(o.Symbols.Select(s => m.GetInstrument(s, ct))));
api.MapGet("/market/{symbol}/quote", (string symbol, IMarketData m, MarketOptions o, CancellationToken ct) => m.GetQuote(Known(symbol, o), ct));
api.MapGet("/market/{symbol}/candles", async (string symbol, int granularity, int bars, CandleStore store, IMarketData m, MarketOptions o, CancellationToken ct) =>
{
    var set = await store.Get(Known(symbol, o), granularity, bars, ct);
    var closes = set.Candles.Select(c => c.Close).ToArray();
    return new
    {
        m.Source, Status = m.QuoteStatus == DataStatus.Synthetic ? DataStatus.Synthetic : DataStatus.Historical, set.Missing, set.Candles,
        Indicators = new { Sma20 = Indicators.Sma(closes, 20), Sma50 = Indicators.Sma(closes, 50), Rsi14 = Indicators.Rsi(closes, 14), Atr14 = Indicators.Atr(set.Candles, 14) },
    };
});

var accounts = api.MapGroup("/paper/accounts");
accounts.MapGet("/", (ClaimsPrincipal p, TradingService t, CancellationToken ct) => t.ListAccounts(p.Actor(), ct));
accounts.MapPost("/", async (CreateAccountRequest r, ClaimsPrincipal p, TradingService t, CancellationToken ct) => new { id = await t.CreateAccount(p.Actor(), r, ct) }).RequireAuthorization(Permissions.Trade);
accounts.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal p, TradingService t, CancellationToken ct) => t.GetAccount(p.Actor(), id, ct));
accounts.MapGet("/{id:guid}/history", (Guid id, ClaimsPrincipal p, HistoryService h, CancellationToken ct) => h.Get(p.Actor(), id, ct));
accounts.MapGet("/{id:guid}/orders", (Guid id, ClaimsPrincipal p, TradingService t, CancellationToken ct) => t.ListOrders(p.Actor(), id, ct));
accounts.MapPost("/{id:guid}/orders", async (Guid id, OrderRequest r, ClaimsPrincipal p, TradingService t, CancellationToken ct) => (await t.PlaceOrder(p.Actor(), id, r, ct)).View()).RequireAuthorization(Permissions.Trade);
accounts.MapDelete("/{id:guid}/orders/{orderId:guid}", async (Guid id, Guid orderId, ClaimsPrincipal p, TradingService t, CancellationToken ct) => { await t.CancelOrder(p.Actor(), id, orderId, ct); return Results.NoContent(); }).RequireAuthorization(Permissions.Trade);
accounts.MapPut("/{id:guid}/risk-policy", async (Guid id, PolicyRequest r, ClaimsPrincipal p, TradingService t, CancellationToken ct) => { await t.UpdatePolicy(p.Actor(), id, r, ct); return Results.NoContent(); }).RequireAuthorization(Permissions.ManageRisk);
accounts.MapPut("/{id:guid}/kill-switch", async (Guid id, KillSwitchRequest r, ClaimsPrincipal p, TradingService t, CancellationToken ct) => { await t.SetKillSwitch(p.Actor(), id, r.On, ct); return Results.NoContent(); }).RequireAuthorization(Permissions.Trade);

var backtests = api.MapGroup("/backtests");
backtests.MapGet("/", (ClaimsPrincipal p, BacktestService b, CancellationToken ct) => b.List(p.Actor(), ct));
backtests.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal p, BacktestService b, CancellationToken ct) => b.Get(p.Actor(), id, ct));
backtests.MapPost("/", async (BacktestRequest r, ClaimsPrincipal p, BacktestService b, CancellationToken ct) => new { id = await b.Run(p.Actor(), r, ct) }).RequireAuthorization(Permissions.Research);

var strategies = api.MapGroup("/strategies");
strategies.MapGet("/", (ClaimsPrincipal p, BotService b, CancellationToken ct) => b.ListStrategies(p.Actor(), ct));
strategies.MapPost("/", async (StrategyRequest r, ClaimsPrincipal p, BotService b, CancellationToken ct) => new { id = await b.CreateStrategy(p.Actor(), r, ct) }).RequireAuthorization(Permissions.Research);
strategies.MapPost("/{id:guid}/versions", async (Guid id, StrategyRequest r, ClaimsPrincipal p, BotService b, CancellationToken ct) => new { version = await b.AddVersion(p.Actor(), id, r, ct) }).RequireAuthorization(Permissions.Research);

var bots = api.MapGroup("/bots");
bots.MapGet("/", (ClaimsPrincipal p, BotService b, CancellationToken ct) => b.List(p.Actor(), ct));
bots.MapPost("/", async (BotRequest r, ClaimsPrincipal p, BotService b, CancellationToken ct) => new { id = await b.Create(p.Actor(), r, ct) }).RequireAuthorization(Permissions.Trade);
bots.MapPut("/{id:guid}", async (Guid id, BotRequest r, ClaimsPrincipal p, BotService b, CancellationToken ct) => { await b.Configure(p.Actor(), id, r, ct); return Results.NoContent(); }).RequireAuthorization(Permissions.Trade);
bots.MapGet("/{id:guid}/events", (Guid id, ClaimsPrincipal p, BotService b, CancellationToken ct) => b.Events(p.Actor(), id, ct));
foreach (var (action, status) in new[] { ("start", "Running"), ("pause", "Paused"), ("stop", "Stopped") })
    bots.MapPost($"/{{id:guid}}/{action}", async (Guid id, ClaimsPrincipal p, BotService b, CancellationToken ct) => { await b.SetStatus(p.Actor(), id, status, ct); return Results.NoContent(); }).RequireAuthorization(Permissions.Trade);

api.MapGet("/alerts", (int? take, ClaimsPrincipal p, AlertService s, CancellationToken ct) => s.List(p.Actor(), take ?? 100, ct));
api.MapPost("/alerts/read", async (ReadAlertsRequest r, ClaimsPrincipal p, AlertService s, CancellationToken ct) => { await s.MarkRead(p.Actor(), r.UpTo, ct); return Results.NoContent(); });

// Every role can learn. Progress is private to each person.
var academy = api.MapGroup("/academy");
academy.MapGet("/", (ClaimsPrincipal p, AcademyService s, CancellationToken ct) => s.Overview(p.Actor(), ct));
academy.MapGet("/lessons/{slug}", (string slug, ClaimsPrincipal p, AcademyService s, CancellationToken ct) => s.Get(p.Actor(), slug, ct));
academy.MapPost("/lessons/{slug}/check", (string slug, CheckRequest r, ClaimsPrincipal p, AcademyService s, CancellationToken ct) => s.Check(p.Actor(), slug, r, ct));
academy.MapGet("/practical", (ClaimsPrincipal p, AcademyService s, CancellationToken ct) => s.GetPractical(p.Actor(), ct));
academy.MapPost("/practical", (PracticalRequest r, ClaimsPrincipal p, AcademyService s, CancellationToken ct) => s.CheckPractical(p.Actor(), r, ct)).RequireAuthorization(Permissions.Trade);

var models = api.MapGroup("/models");
models.MapGet("/", (ClaimsPrincipal p, ModelService m, CancellationToken ct) => m.List(p.Actor(), ct));
models.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal p, ModelService m, CancellationToken ct) => m.Get(p.Actor(), id, ct));
models.MapPost("/", async (TrainRequest r, ClaimsPrincipal p, ModelService m, CancellationToken ct) => new { id = await m.Train(p.Actor(), r, ct) }).RequireAuthorization(Permissions.Research);
models.MapPost("/{id:guid}/retire", async (Guid id, ClaimsPrincipal p, ModelService m, CancellationToken ct) => { await m.Retire(p.Actor(), id, ct); return Results.NoContent(); }).RequireAuthorization(Permissions.Research);
models.MapPost("/{id:guid}/strategy", async (Guid id, ModelStrategyRequest r, ClaimsPrincipal p, BotService b, CancellationToken ct) => new { id = await b.CreateModelStrategy(p.Actor(), id, r, ct) }).RequireAuthorization(Permissions.Research);

app.Run();

namespace Ynot.Api
{
    public sealed record MarketOptions(string[] Symbols);
    public sealed record KillSwitchRequest(bool On);
}
