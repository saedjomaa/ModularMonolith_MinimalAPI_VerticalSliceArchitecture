using CourseHub.Courses.Domain;
using CourseHub.Shared.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Courses.Infrastructure;

/// <summary>
/// The Courses module's own DbContext, in the "courses" schema.
/// Domain events of saved aggregates become outbox messages automatically (OutboxInterceptor).
/// Courses consumes no events, so it has an outbox but no inbox.
/// </summary>
internal sealed class CoursesDbContext(DbContextOptions<CoursesDbContext> options) : DbContext(options)
{
    public const string Schema = "courses";

    public DbSet<Course> Courses => Set<Course>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoursesDbContext).Assembly);
        modelBuilder.AddOutbox(); // publishes only
    }
}
