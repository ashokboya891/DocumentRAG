using DocumentRAG.Models.Options;
using DocumentRAG.Services.FlowPilot;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Auth;

public class UserInfo
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public List<string> Roles { get; set; } = new List<string>();
}

/// <summary>What login, register and refresh return.</summary>
public class AuthResult
{
    public string AccessToken { get; set; } = "";
    public DateTimeOffset AccessTokenExpiresAt { get; set; }
    public string RefreshToken { get; set; } = "";
    public UserInfo User { get; set; } = new UserInfo();
}

/// <summary>Either a result, or the reason it failed (shown to the user).</summary>
public class AuthOutcome
{
    public AuthResult? Result { get; set; }
    public string? Error { get; set; }
}

/// <summary>Register, login, refresh, logout, and the admin's "give roles".</summary>
public class AuthService
{
    /// <summary>Roles a person can have. "auditor" is not here: it is only for FlowPilot's own service token.</summary>
    public static readonly string[] KnownRoles =
    {
        "employee", "admin", "developer",
        "requester", "procurement-reviewer", "finance-reviewer", "manager"
    };

    private readonly FlowPilotDbContext _db;
    private readonly TokenService _tokens;
    private readonly JwtOptions _options;
    private readonly PasswordHasher<AppUser> _hasher = new PasswordHasher<AppUser>();

    public AuthService(FlowPilotDbContext db, TokenService tokens, IOptions<JwtOptions> options)
    {
        _db = db;
        _tokens = tokens;
        _options = options.Value;
    }

    /// <summary>New users get "employee" and "requester". Other roles are given by an admin.</summary>
    public async Task<AuthOutcome> RegisterAsync(string userName, string displayName, string password, CancellationToken ct)
    {
        var id = userName.Trim().ToLowerInvariant();

        if (id.Length < 3 || !IsSimpleName(id))
        {
            return Fail("User name: at least 3 characters, only letters, digits, '.', '-' or '_'.");
        }

        if (password.Length < 8)
        {
            return Fail("Password: at least 8 characters.");
        }

        if (await _db.Users.AnyAsync(u => u.Id == id, ct))
        {
            return Fail("That user name is taken.");
        }

        var user = new AppUser
        {
            Id = id,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id : displayName.Trim(),
            Roles = "employee,requester",
            CreatedAt = DateTimeOffset.UtcNow
        };

        user.PasswordHash = _hasher.HashPassword(user, password);

        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        return await IssueAsync(user, ct);
    }

    public async Task<AuthOutcome> LoginAsync(string userName, string password, CancellationToken ct)
    {
        var id = userName.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

        // Same message for "no such user" and "wrong password": do not tell an attacker which user names exist.
        if (user == null)
        {
            return Fail("Wrong user name or password.");
        }

        var check = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);

        if (check == PasswordVerificationResult.Failed)
        {
            return Fail("Wrong user name or password.");
        }

        return await IssueAsync(user, ct);
    }

    /// <summary>
    /// Trades a refresh token for new tokens. The old one is revoked (rotation).
    /// If a REVOKED token comes back, someone copied it: every session of that user is ended.
    /// </summary>
    public async Task<AuthOutcome> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.Hash(refreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored == null)
        {
            return Fail("Please sign in again.");
        }

        if (stored.RevokedAt != null)
        {
            await RevokeAllAsync(stored.UserId, ct);
            return Fail("Please sign in again.");
        }

        if (stored.ExpiresAt < DateTimeOffset.UtcNow)
        {
            return Fail("Please sign in again.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId, ct);

        if (user == null)
        {
            return Fail("Please sign in again.");
        }

        stored.RevokedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        return await IssueAsync(user, ct);
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.Hash(refreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored != null && stored.RevokedAt == null)
        {
            stored.RevokedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    /// <summary>Admin only (checked by the controller). Returns an error text, or null when done.</summary>
    public async Task<string?> SetRolesAsync(string userId, List<string> roles, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user == null)
        {
            return "No such user.";
        }

        var clean = new List<string>();

        foreach (var role in roles)
        {
            var value = role.Trim().ToLowerInvariant();

            if (Array.IndexOf(KnownRoles, value) < 0)
            {
                return $"Unknown role '{role}'. Known: {string.Join(", ", KnownRoles)}.";
            }

            if (!clean.Contains(value))
            {
                clean.Add(value);
            }
        }

        user.Roles = string.Join(",", clean);
        await _db.SaveChangesAsync(ct);

        // New roles take effect at the next refresh (at most AccessTokenMinutes later).
        return null;
    }

    public async Task<List<UserInfo>> ListUsersAsync(CancellationToken ct)
    {
        var users = await _db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync(ct);
        var result = new List<UserInfo>();

        foreach (var user in users)
        {
            result.Add(ToInfo(user));
        }

        return result;
    }

    /// <summary>Development only: the fictional demo people. Does nothing if they exist.</summary>
    public async Task SeedDemoUsersAsync(string password, CancellationToken ct)
    {
        var people = new List<string[]>
        {
            new[] { "admin", "Admin", "admin,developer,employee" },
            new[] { "asha", "Asha Verma", "employee,requester" },
            new[] { "ravi", "Ravi Kumar", "employee,requester" },
            new[] { "priya", "Priya Nair", "employee,procurement-reviewer" },
            new[] { "kiran", "Kiran Rao", "employee,finance-reviewer" },
            new[] { "meena", "Meena Iyer", "employee,manager" }
        };

        foreach (var person in people)
        {
            var id = person[0];

            if (await _db.Users.AnyAsync(u => u.Id == id, ct))
            {
                continue;
            }

            var user = new AppUser { Id = id, DisplayName = person[1], Roles = person[2], CreatedAt = DateTimeOffset.UtcNow };
            user.PasswordHash = _hasher.HashPassword(user, password);
            _db.Users.Add(user);
        }

        await _db.SaveChangesAsync(ct);
    }

    public static UserInfo ToInfo(AppUser user)
    {
        return new UserInfo { Id = user.Id, DisplayName = user.DisplayName, Roles = user.RoleList() };
    }

    private async Task<AuthOutcome> IssueAsync(AppUser user, CancellationToken ct)
    {
        var expiresAt = _tokens.AccessTokenExpiry();
        var refreshToken = TokenService.NewRefreshToken();

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = TokenService.Hash(refreshToken),
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_options.RefreshTokenDays)
        });

        await _db.SaveChangesAsync(ct);

        return new AuthOutcome
        {
            Result = new AuthResult
            {
                AccessToken = _tokens.CreateAccessToken(user, expiresAt),
                AccessTokenExpiresAt = expiresAt,
                RefreshToken = refreshToken,
                User = ToInfo(user)
            }
        };
    }

    private async Task RevokeAllAsync(string userId, CancellationToken ct)
    {
        var active = await _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);

        foreach (var token in active)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
    }

    private static bool IsSimpleName(string value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '.' && character != '-' && character != '_')
            {
                return false;
            }
        }

        return true;
    }

    private static AuthOutcome Fail(string error)
    {
        return new AuthOutcome { Error = error };
    }
}
