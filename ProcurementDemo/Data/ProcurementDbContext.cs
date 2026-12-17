using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ProcurementDemo.Models;

namespace ProcurementDemo.Data;

public class ProcurementDbContext : DbContext
{
    public ProcurementDbContext(DbContextOptions<ProcurementDbContext> options)
        : base(options)
    {
    }

    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
    public DbSet<DecisionRecord> Decisions => Set<DecisionRecord>();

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
        var request = modelBuilder.Entity<PurchaseRequest>();
        request.Ignore(r => r.Total);

        // EF checks this on every save: if someone else saved a newer version in between, SaveChanges fails.
        request.Property(r => r.Version).IsConcurrencyToken();

        // SQLite has no decimal type; store as double (fine for a demo with rupee amounts).
        request.Property(r => r.UnitPrice).HasConversion<double>();

        var decision = modelBuilder.Entity<DecisionRecord>();
        decision.HasIndex(d => d.PurchaseRequestId);

        // The database itself refuses the same key twice: the last line of defence against double execution.
        decision.HasIndex(d => d.IdempotencyKey).IsUnique();
    }
}
