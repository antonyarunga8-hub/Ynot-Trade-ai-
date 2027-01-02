using System.Collections.Concurrent;
using System.Text.Json;
using Dapper;
using Npgsql;
using Ynot.Domain;

namespace Ynot.Api;

public sealed record TrainRequest(string? Symbol, int Granularity, ModelKind Kind, int Horizon = 1, int Bars = 6000);
public sealed record ModelStrategyRequest(string? Name);

/// <summary>Fits one model. The caller decides what data it sees and checks what comes back.</summary>
public interface ITrainer
{
    Task<string> Versions(CancellationToken ct);
    Task<(ModelArtifact Model, double[] Probabilities)> Fit(ModelKind kind, double[][] rows, bool[] labels, double[][] probe, CancellationToken ct);
}

public sealed class HttpTrainer(HttpClient http) : ITrainer
{
    sealed record Health(string Versions);
    sealed record Fitted(ModelArtifact Model, double[] Probabilities);

    public async Task<string> Versions(CancellationToken ct) => (await Call<Health>(new(HttpMethod.Get, "health"), ct)).Versions;
    public async Task<(ModelArtifact, double[])> Fit(ModelKind kind, double[][] rows, bool[] labels, double[][] probe, CancellationToken ct)
    {
        var r = await Call<Fitted>(new(HttpMethod.Post, "fit") { Content = JsonContent.Create(new { kind, rows, labels, probe }, options: Json.Options) }, ct);
        return (r.Model, r.Probabilities);
    }

    async Task<T> Call<T>(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(Json.Options, ct) ?? throw new JsonException();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new ApiError(503, "TRAINER_UNAVAILABLE", "The model trainer is not responding. Start it and try again.");
        }
    }
}

/// <summary>Trains, scores and keeps models. Training runs in this process, one model at a time for each organization.</summary>
public sealed class ModelService(Db db, CandleStore candles, IMarketData market, ITrainer trainer, MarketOptions options, IHostApplicationLifetime life, ILogger<ModelService> log)
{
    public static readonly int[] Horizons = [1, 6, 24], History = [1500, 3000, 6000, 10000];
    static readonly BacktestSettings Costs = new(10_000m, 0.006m, 0.0001m, 0.0002m, 100, 50, TimeSpan.Zero);
    readonly ConcurrentDictionary<Guid, byte> running = new();

    sealed class Row
    {
        public Guid Id { get; init; }
        public int Number { get; init; }
        public string Kind { get; init; } = "";
        public string Symbol { get; init; } = "";
        public int Granularity { get; init; }
        public int Horizon { get; init; }
        public int Bars { get; init; }
        public string Status { get; init; } = "";
        public string? Error { get; init; }
        public string? Report { get; init; }
        public string? Artifact { get; init; }
        public string? DataSource { get; init; }
        public string? DataSha256 { get; init; }
        public int? MissingBars { get; init; }
        public string? Trainer { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? RetiredAt { get; init; }
    }
    const string Columns = "id, number, kind, symbol, granularity, horizon, bars, status, error, data_source, data_sha256, missing_bars, trainer, created_at, retired_at";

    public async Task<Guid> Train(Actor a, TrainRequest r, CancellationToken ct)
    {
        if (r.Symbol is null || !options.Symbols.Contains(r.Symbol)) throw ApiError.Invalid("Unknown instrument.");
        if (!CandleStore.Granularities.Contains(r.Granularity)) throw ApiError.Invalid("Unsupported timeframe.");
        if (!Enum.IsDefined(r.Kind)) throw ApiError.Invalid("Choose a model type.");
        if (!Horizons.Contains(r.Horizon)) throw ApiError.Invalid("Choose a listed forecast length.");
        if (!History.Contains(r.Bars)) throw ApiError.Invalid("Choose a listed history length.");
        var versions = await trainer.Versions(ct);
        var id = Guid.CreateVersion7();
        running[id] = 0; // before the row exists, so it never looks interrupted
        int attempt;
        try
        {
            attempt = await db.Tenant(a.OrgId, a.UserId, async c =>
            {
                await CloseInterrupted(c);
                var number = await c.QuerySingleAsync<int>("SELECT coalesce(max(number), 0) + 1 FROM models");
                await c.ExecuteAsync("INSERT INTO models (id, org_id, number, kind, symbol, granularity, horizon, bars, created_by) VALUES (@id, @OrgId, @number, @kind, @Symbol, @Granularity, @Horizon, @Bars, @UserId)",
                    new { id, a.OrgId, number, kind = r.Kind.ToString(), r.Symbol, r.Granularity, r.Horizon, r.Bars, a.UserId });
                await Db.Audit(c, a.OrgId, a.UserId, "model.training_started", id.ToString(), new { number, r.Kind, r.Symbol, r.Granularity, r.Horizon, r.Bars });
                // Every scored attempt counts, whatever its market or settings.
                return await c.QuerySingleAsync<int>("SELECT count(*)::int + 1 FROM models WHERE status IN ('Passed','Rejected')");
            }, ct);
        }
        catch (Exception e)
        {
            running.TryRemove(id, out _);
            if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) throw new ApiError(409, "TRAINING_RUNNING", "Your organization is already training a model. Wait for it to finish.");
            throw;
        }
        _ = Task.Run(() => Run(a, id, r, attempt, versions, life.ApplicationStopping), CancellationToken.None);
        return id;
    }

    async Task Run(Actor a, Guid id, TrainRequest r, int attempt, string versions, CancellationToken ct)
    {
        try
        {
            string? error;
            try
            {
                var data = await candles.Get(r.Symbol!, r.Granularity, r.Bars, ct, History[^1]);
                if (data.Missing > r.Bars / 20) throw ApiError.Invalid($"{data.Missing} of {r.Bars} bars are missing at the provider. Choose a shorter history.");
                var (report, artifact) = await ModelLab.Evaluate(data.Candles, r.Horizon, attempt, Costs with { BarLength = TimeSpan.FromSeconds(r.Granularity) }, (rows, labels, probe) => trainer.Fit(r.Kind, rows, labels, probe, ct));
                await db.Tenant(a.OrgId, a.UserId, async c =>
                {
                    var status = report.Passed ? "Passed" : "Rejected";
                    await c.ExecuteAsync("""
                        UPDATE models SET status = @status, report = @report::jsonb, artifact = @artifact::jsonb, data_source = @Source, data_sha256 = @hash, missing_bars = @Missing, trainer = @versions WHERE id = @id
                        """, new { id, status, report = Json.Write(report), artifact = Json.Write(artifact), market.Source, hash = BacktestService.Fingerprint(data.Candles), data.Missing, versions });
                    await Db.Audit(c, a.OrgId, a.UserId, report.Passed ? "model.passed" : "model.rejected", id.ToString(), new { attempt, report.PValue, failed = report.Checks.Where(x => !x.Passed).Select(x => x.Name) });
                    return 0;
                }, ct);
                return;
            }
            catch (ApiError e) { error = e.Message; }
            catch (ArgumentException e) { error = e.Message; }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "Training model {Model} failed", id); error = "Training failed because of an internal error."; }
            await db.Tenant(a.OrgId, a.UserId, async c =>
            {
                await c.ExecuteAsync("UPDATE models SET status = 'Error', error = @error WHERE id = @id", new { id, error });
                await Db.Audit(c, a.OrgId, a.UserId, "model.training_failed", id.ToString(), new { error });
                return 0;
            }, ct);
        }
        catch (OperationCanceledException) { } // shutting down; the next visit marks it as interrupted
        catch (Exception e) { log.LogError(e, "Could not record the result of model {Model}", id); }
        finally { running.TryRemove(id, out _); }
    }

    /// <summary>A model still marked as training that this process is not training was cut off by a restart.</summary>
    Task<int> CloseInterrupted(NpgsqlConnection c) =>
        c.ExecuteAsync("UPDATE models SET status = 'Error', error = 'Training was interrupted by a restart. Train it again.' WHERE status = 'Training' AND id <> ALL(@ids)", new { ids = running.Keys.ToArray() });

    public Task<IEnumerable<object>> List(Actor a, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        await CloseInterrupted(c);
        return (await c.QueryAsync<Row>($"SELECT {Columns}, (report - 'equity' - 'holdEquity' - 'folds')::text AS report FROM models ORDER BY number DESC LIMIT 100")).Select(View);
    }, ct);

    public Task<object> Get(Actor a, Guid id, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
        View(await c.QuerySingleOrDefaultAsync<Row>($"SELECT {Columns}, report::text AS report FROM models WHERE id = @id", new { id }) ?? throw ApiError.NotFound("Model")), ct);

    static object View(Row r) => new
    {
        r.Id, r.Number, r.Kind, r.Symbol, r.Granularity, r.Horizon, r.Bars, r.Status, r.Error, r.DataSource, r.DataSha256, r.MissingBars, r.Trainer, r.CreatedAt, r.RetiredAt,
        Report = r.Report is null ? (JsonElement?)null : Json.Read<JsonElement>(r.Report),
    };

    public Task Retire(Actor a, Guid id, CancellationToken ct) => db.Tenant(a.OrgId, a.UserId, async c =>
    {
        if (await c.ExecuteAsync("UPDATE models SET retired_at = now() WHERE id = @id AND status = 'Passed' AND retired_at IS NULL", new { id }) == 0)
            throw new ApiError(409, "MODEL_NOT_ACTIVE", "Only an approved model can be retired.");
        await Db.Audit(c, a.OrgId, a.UserId, "model.retired", id.ToString());
        return 0;
    }, ct);

    /// <summary>Returns the model only while it may drive a bot.</summary>
    internal static async Task<(ModelArtifact Model, string Symbol, int Granularity)?> Usable(NpgsqlConnection c, Guid? id)
    {
        var r = await c.QuerySingleOrDefaultAsync<Row>($"SELECT {Columns}, artifact::text AS artifact FROM models WHERE id = @id AND status = 'Passed' AND retired_at IS NULL", new { id });
        if (r is null) return null;
        var model = Json.Read<ModelArtifact>(r.Artifact!);
        model.Check();
        return (model, r.Symbol, r.Granularity);
    }
}
