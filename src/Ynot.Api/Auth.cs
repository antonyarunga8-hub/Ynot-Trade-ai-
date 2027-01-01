using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Dapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Ynot.Api;

public sealed record RegisterRequest(string? Email, string? Password, string? OrganizationName, string? InvitationToken);
public sealed record LoginRequest(string? Email, string? Password);
public sealed record InviteRequest(string? Email, string? Role);

public sealed class AuthService(Db db)
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);
    const int MaxFailures = 5;
    static readonly PasswordHasher<string> Hasher = new();
    static readonly string DummyHash = Hasher.HashPassword("", Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));

    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public async Task<string> Register(RegisterRequest r, CancellationToken ct)
    {
        var email = NormalizeEmail(r.Email);
        if (r.Password is not { Length: >= 12 and <= 128 }) throw ApiError.Invalid("Use a password of 12 to 128 characters.");

        Guid orgId; string role; byte[]? invitation = null; string orgName = "";
        if (!string.IsNullOrWhiteSpace(r.InvitationToken))
        {
            invitation = Hash(r.InvitationToken.Trim());
            var found = await db.Shared(c => c.QuerySingleOrDefaultAsync<(Guid OrgId, string Email, string Role)?>(
                "SELECT org_id, email, role FROM find_invitation(@invitation)", new { invitation }), ct);
            if (found is null || found.Value.Email != email)
                throw new ApiError(400, "INVITATION_INVALID", "This invitation is not valid for that email address, or it has expired.");
            (orgId, role) = (found.Value.OrgId, found.Value.Role);
        }
        else
        {
            orgName = r.OrganizationName?.Trim() ?? "";
            if (orgName.Length is < 1 or > 100) throw ApiError.Invalid("Enter an organization name of up to 100 characters.");
            (orgId, role) = (Guid.CreateVersion7(), "owner");
        }

        var userId = Guid.CreateVersion7();
        var hash = Hasher.HashPassword("", r.Password);
        try
        {
            return await db.Tenant(orgId, userId, async c =>
            {
                await c.ExecuteAsync("INSERT INTO users (id, email, password_hash) VALUES (@userId, @email, @hash)", new { userId, email, hash });
                if (invitation is null)
                    await c.ExecuteAsync("INSERT INTO organizations (id, name) VALUES (@orgId, @orgName)", new { orgId, orgName });
                else if (await c.ExecuteAsync("UPDATE invitations SET accepted_at = now() WHERE token_hash = @invitation AND accepted_at IS NULL", new { invitation }) != 1)
                    throw new ApiError(400, "INVITATION_INVALID", "This invitation has already been used.");
                await c.ExecuteAsync("INSERT INTO memberships (org_id, user_id, role) VALUES (@orgId, @userId, @role)", new { orgId, userId, role });
                await Db.Audit(c, orgId, userId, invitation is null ? "organization.created" : "member.joined", email, new { role });
                return await OpenSession(c, userId, orgId);
            }, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ApiError(409, "EMAIL_IN_USE", "An account with this email already exists.");
        }
    }

    public async Task<string> Login(LoginRequest r, CancellationToken ct)
    {
        var failed = new ApiError(401, "LOGIN_FAILED", "Email or password is incorrect, or the account is temporarily locked.");
        var email = (r.Email ?? "").Trim().ToLowerInvariant();
        var password = r.Password ?? "";
        if (password.Length > 128) throw failed;
        // Count the attempt before checking the password, so parallel guesses cannot slip past the limit.
        var user = await db.Shared(c => c.QuerySingleOrDefaultAsync<(Guid Id, string Hash, bool Allowed)?>("""
            WITH before AS (SELECT id, locked_until FROM users WHERE email = @email FOR UPDATE)
            UPDATE users u SET
              failed_logins = CASE WHEN b.locked_until > now() THEN u.failed_logins WHEN u.failed_logins + 1 >= @max THEN 0 ELSE u.failed_logins + 1 END,
              locked_until = CASE WHEN b.locked_until > now() THEN u.locked_until WHEN u.failed_logins + 1 >= @max THEN now() + interval '15 minutes' END
            FROM before b WHERE u.id = b.id
            RETURNING u.id, u.password_hash, (b.locked_until IS NULL OR b.locked_until <= now())
            """, new { email, max = MaxFailures }), ct);
        // Verify something even for unknown emails, so response time does not reveal which ones exist.
        var ok = Hasher.VerifyHashedPassword("", user?.Hash ?? DummyHash, password) != PasswordVerificationResult.Failed;
        if (user is null || !user.Value.Allowed || !ok) throw failed;

        var userId = user.Value.Id;
        var orgId = await db.Tenant(Guid.Empty, userId, c => c.QueryFirstOrDefaultAsync<Guid?>(
            "SELECT org_id FROM memberships WHERE user_id = @userId ORDER BY created_at LIMIT 1", new { userId }), ct) ?? throw failed;
        return await db.Tenant(orgId, userId, async c =>
        {
            await c.ExecuteAsync("UPDATE users SET failed_logins = 0, locked_until = NULL WHERE id = @userId", new { userId });
            await Db.Audit(c, orgId, userId, "session.opened");
            return await OpenSession(c, userId, orgId);
        }, ct);
    }

    public Task Logout(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        return db.Shared(c => c.ExecuteAsync("DELETE FROM sessions WHERE token_hash = @hash OR expires_at < now()", new { hash }), ct);
    }

    public async Task<Actor?> Resolve(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        var s = await db.Shared(c => c.QuerySingleOrDefaultAsync<(Guid UserId, Guid OrgId)?>(
            "SELECT user_id, org_id FROM sessions WHERE token_hash = @hash AND expires_at > now()", new { hash }), ct);
        if (s is not var (userId, orgId)) return null;
        // The role is read on every request, so a change takes effect at once.
        var role = await db.Tenant(orgId, userId, c => c.QuerySingleOrDefaultAsync<string>(
            "SELECT role FROM memberships WHERE org_id = @orgId AND user_id = @userId", new { orgId, userId }), ct);
        return role is null ? null : new(userId, orgId, role);
    }

    /// <summary>Returns the token once. No email provider is connected, so the administrator passes it on.</summary>
    public async Task<object> Invite(Actor actor, InviteRequest r, CancellationToken ct)
    {
        var email = NormalizeEmail(r.Email);
        if (r.Role is not ("admin" or "trader" or "analyst" or "viewer")) throw ApiError.Invalid("Choose admin, trader, analyst or viewer.");
        var token = NewToken();
        var expiresAt = DateTime.UtcNow.AddDays(7);
        await db.Tenant(actor.OrgId, actor.UserId, async c =>
        {
            await c.ExecuteAsync("INSERT INTO invitations (token_hash, org_id, email, role, expires_at, created_by) VALUES (@hash, @OrgId, @email, @Role, @expiresAt, @UserId)",
                new { hash = Hash(token), actor.OrgId, email, r.Role, expiresAt, actor.UserId });
            await Db.Audit(c, actor.OrgId, actor.UserId, "member.invited", email, new { role = r.Role });
            return 0;
        }, ct);
        return new { token, email, role = r.Role, expiresAt };
    }

    static async Task<string> OpenSession(NpgsqlConnection c, Guid userId, Guid orgId)
    {
        var token = NewToken();
        await c.ExecuteAsync("INSERT INTO sessions (token_hash, user_id, org_id, expires_at) VALUES (@hash, @userId, @orgId, @expires)",
            new { hash = Hash(token), userId, orgId, expires = DateTime.UtcNow + SessionLifetime });
        return token;
    }

    static string NormalizeEmail(string? value)
    {
        var email = (value ?? "").Trim().ToLowerInvariant();
        if (email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email) throw ApiError.Invalid("Enter a valid email address.");
        return email;
    }
}

public sealed class SessionHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, AuthService auth)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session", Cookie = "ynot_session";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Cookies[Cookie] is not { Length: 64 } token) return AuthenticateResult.NoResult();
        if (await auth.Resolve(token, Context.RequestAborted) is not { } a) return AuthenticateResult.Fail("Session expired.");
        var identity = new ClaimsIdentity([new("sub", a.UserId.ToString()), new("org", a.OrgId.ToString()), new("role", a.Role)], SchemeName);
        return AuthenticateResult.Success(new(new(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties p) => Write(401, "NOT_SIGNED_IN", "Sign in to continue.");
    protected override Task HandleForbiddenAsync(AuthenticationProperties p) => Write(403, "NOT_PERMITTED", "Your role does not allow this.");
    Task Write(int status, string code, string message)
    {
        Response.StatusCode = status;
        return Response.WriteAsJsonAsync(new { code, message });
    }
}
