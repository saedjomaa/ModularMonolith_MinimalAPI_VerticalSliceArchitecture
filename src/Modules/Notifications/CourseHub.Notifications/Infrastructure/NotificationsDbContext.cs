using CourseHub.Notifications.Domain;
using CourseHub.Shared.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Notifications.Infrastructure;

/// <summary>
/// The Notifications module's own DbContext, in the "notifications" schema: the message log,
/// and the inbox where EnrollmentConfirmed arrives. It publishes nothing, so it has no outbox.
/// </summary>
internal sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public const string Schema = "notifications";

    public DbSet<SentMessage> MessageLog => Set<SentMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsDbContext).Assembly);
        modelBuilder.AddInbox(); // consumes events only
    }
}
