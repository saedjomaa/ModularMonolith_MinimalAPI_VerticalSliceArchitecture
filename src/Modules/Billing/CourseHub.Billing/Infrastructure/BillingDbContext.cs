using CourseHub.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Billing.Infrastructure;

/// <summary>The Billing module's own DbContext, in the "billing" schema.</summary>
internal sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
    public const string Schema = "billing";

    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BillingDbContext).Assembly);
    }
}
