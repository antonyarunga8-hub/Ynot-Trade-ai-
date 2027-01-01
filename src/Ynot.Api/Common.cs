using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ynot.Api;

public static class Json
{
    public static readonly JsonSerializerOptions Options = Configure(new(JsonSerializerDefaults.Web));
    public static JsonSerializerOptions Configure(JsonSerializerOptions o) { o.Converters.Add(new JsonStringEnumConverter()); return o; }
    public static string Write(object value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
}

/// <summary>An expected failure with a stable code and a message that is safe to show.</summary>
public sealed class ApiError(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public static ApiError NotFound(string what) => new(404, "NOT_FOUND", $"{what} was not found.");
    public static ApiError Invalid(string message) => new(400, "INVALID_REQUEST", message);
}

public sealed record Actor(Guid UserId, Guid OrgId, string Role);

public static class Permissions
{
    public const string View = "view", Research = "research", Trade = "trade", ManageRisk = "risk.manage", ManageOrg = "org.manage", ReadAudit = "audit.read";

    static readonly Dictionary<string, string[]> ByRole = new()
    {
        ["owner"] = [View, Research, Trade, ManageRisk, ManageOrg, ReadAudit],
        ["admin"] = [View, Research, Trade, ManageRisk, ManageOrg, ReadAudit],
        ["trader"] = [View, Research, Trade],
        ["analyst"] = [View, Research],
        ["viewer"] = [View],
    };
    public static readonly string[] All = ByRole["owner"];
    public static string[] For(string role) => ByRole.GetValueOrDefault(role, []);

    public static Actor Actor(this ClaimsPrincipal p) =>
        new(Guid.Parse(p.FindFirstValue("sub")!), Guid.Parse(p.FindFirstValue("org")!), p.FindFirstValue("role")!);
}
