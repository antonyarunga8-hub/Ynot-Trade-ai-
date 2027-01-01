using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Npgsql;

namespace Ynot.Api;

public sealed class Db(NpgsqlDataSource source)
{
    /// <summary>Runs work in one transaction scoped to a tenant. Row-level security hides every other tenant's rows.</summary>
    public async Task<T> Tenant<T>(Guid orgId, Guid? userId, Func<NpgsqlConnection, Task<T>> work, CancellationToken ct = default)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await c.ExecuteAsync("SELECT set_config('app.org_id', @org, true), set_config('app.user_id', @user, true)",
            new { org = orgId.ToString(), user = userId?.ToString() ?? "" });
        var result = await work(c);
        await tx.CommitAsync(ct);
        return result;
    }

    /// <summary>For shared tables only. Tenant tables return nothing here.</summary>
    public async Task<T> Shared<T>(Func<NpgsqlConnection, Task<T>> work, CancellationToken ct = default)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        return await work(c);
    }

    public static Task Audit(NpgsqlConnection c, Guid orgId, Guid? userId, string action, string? subject = null, object? detail = null) =>
        c.ExecuteAsync("INSERT INTO audit_log (org_id, user_id, action, subject, detail) VALUES (@orgId, @userId, @action, @subject, @json::jsonb)",
            new { orgId, userId, action, subject, json = Json.Write(detail ?? new { }) });
}

public static class Migrator
{
    public static async Task Run(string connectionString, ILogger log)
    {
        await using var c = new NpgsqlConnection(connectionString);
        await c.OpenAsync();
        await c.ExecuteAsync("SELECT pg_advisory_lock(727001)");
        await c.ExecuteAsync("CREATE TABLE IF NOT EXISTS schema_migrations (name text PRIMARY KEY, sha256 text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())");
        var applied = (await c.QueryAsync<(string Name, string Hash)>("SELECT name, sha256 FROM schema_migrations")).ToDictionary(x => x.Name, x => x.Hash);
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".sql")).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            var sql = (await reader.ReadToEndAsync()).ReplaceLineEndings("\n");
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            if (applied.TryGetValue(name, out var existing))
            {
                if (existing != hash) throw new InvalidOperationException($"Migration {name} was edited after it was applied. Add a new migration instead.");
                continue;
            }
            await using var tx = await c.BeginTransactionAsync();
            await using (var cmd = new NpgsqlCommand(sql, c)) await cmd.ExecuteNonQueryAsync();
            await c.ExecuteAsync("INSERT INTO schema_migrations (name, sha256) VALUES (@name, @hash)", new { name, hash });
            await tx.CommitAsync();
            log.LogInformation("Applied migration {Name}", name);
        }
    }
}
