using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DocumentRAG.Services.FlowPilot;

/// <summary>A person who can sign in.</summary>
public class AppUser
{
    /// <summary>The user name, e.g. "asha". Also the "sub" claim in the token.</summary>
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";

    /// <summary>Only a hash (PasswordHasher: salted PBKDF2). The password itself is never stored.</summary>
    public string PasswordHash { get; set; } = "";

    /// <summary>Comma separated, e.g. "employee,requester".</summary>
    public string Roles { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }

    public List<string> RoleList()
    {
        var result = new List<string>();

        foreach (var role in Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result.Add(role);
        }

        return result;
    }
}

/// <summary>A long-lived token that buys a new access token. Stored only as a hash.</summary>
public class RefreshToken
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set when used (it is replaced), or on logout.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>
/// An action the agent PREPARED. Nothing happens until the same user confirms it.
/// It is tied to the exact request version the user saw, and has its own Idempotency-Key.
/// </summary>
public class ActionProposal
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Operation { get; set; } = "";
    public int RequestId { get; set; }
    public string RequestTitle { get; set; } = "";
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";

    /// <summary>The request's version when the proposal was made. Sent as If-Match on execution.</summary>
    public int RequestVersion { get; set; }
    public string IdempotencyKey { get; set; } = "";

    /// <summary>See <see cref="ProposalStatus"/>.</summary>
    public string Status { get; set; } = ProposalStatus.Pending;
    public string ResultMessage { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}

public static class ProposalStatus
{
    public const string Pending = "Pending";
    public const string Executing = "Executing";
    public const string Executed = "Executed";
    public const string Stale = "Stale";           // the request changed since; nothing done
    public const string Refused = "Refused";       // the Procurement app said no (role, own request, ...)
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
}

/// <summary>
/// Shadow mode: what the AI WOULD have decided at a desk, next to what the human DID decide.
/// Stored apart from the Procurement app; shadow mode never changes the app.
/// </summary>
public class ShadowEvaluation
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public string Stage { get; set; } = "";

    /// <summary>The AI and the human are only compared on the same content version.</summary>
    public int ContentVersion { get; set; }

    /// <summary>Exactly what the AI saw (JSON), and its SHA-256, so it can be proven later.</summary>
    public string SnapshotJson { get; set; } = "";
    public string SnapshotHash { get; set; } = "";

    /// <summary>Approve, SendBack or NeedsHuman.</summary>
    public string AiDecision { get; set; } = "";
    public string AiReasons { get; set; } = "";

    /// <summary>"rules" (plain C# was enough) or "rules+llm".</summary>
    public string CheckedBy { get; set; } = "";
    public string PromptVersion { get; set; } = "";
    public string Model { get; set; } = "";
    public DateTimeOffset EvaluatedAt { get; set; }

    public string? HumanDecision { get; set; }
    public string? HumanReason { get; set; }
    public string? HumanDecidedBy { get; set; }
    public DateTimeOffset? HumanDecidedAt { get; set; }

    /// <summary>See <see cref="ShadowOutcome"/>.</summary>
    public string Outcome { get; set; } = ShadowOutcome.WaitingForHuman;
}

public class FlowPilotDbContext : DbContext
{
    public FlowPilotDbContext(DbContextOptions<FlowPilotDbContext> options)
        : base(options)
    {
    }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ActionProposal> Proposals => Set<ActionProposal>();
    public DbSet<ShadowEvaluation> ShadowEvaluations => Set<ShadowEvaluation>();

    /// <summary>
    /// SQLite has no date type and cannot sort or compare DateTimeOffset text.
    /// Stored as a number instead, so ORDER BY and "&lt; now" work in SQL.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RefreshToken>().HasIndex(t => t.TokenHash).IsUnique();
        modelBuilder.Entity<ActionProposal>().HasIndex(p => p.UserId);

        // One AI evaluation per request, desk and content version.
        modelBuilder.Entity<ShadowEvaluation>()
            .HasIndex(e => new { e.RequestId, e.Stage, e.ContentVersion })
            .IsUnique();
    }
}
