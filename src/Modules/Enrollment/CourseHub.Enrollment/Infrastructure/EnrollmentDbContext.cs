using CourseHub.Enrollment.Domain;
using CourseHub.Shared.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Enrollment.Infrastructure;

/// <summary>
/// The Enrollment module's own DbContext, in the "enrollment" schema.
/// Domain events of saved aggregates become outbox messages automatically (OutboxInterceptor);
/// events from other modules arrive in its inbox (InboxMessages).
/// </summary>
internal sealed class EnrollmentDbContext(DbContextOptions<EnrollmentDbContext> options) : DbContext(options)
{
    public const string Schema = "enrollment";

    public DbSet<CourseSeats> CourseSeats => Set<CourseSeats>();

    public DbSet<StudentEnrollment> Enrollments => Set<StudentEnrollment>();

    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();

    /// <summary>
    /// Loads a course's seats with its <b>active</b> enrollments and its waitlist, tracked for changes.
    /// Cancelled enrollments are history and are not needed to enforce the rules.
    /// </summary>
    public Task<CourseSeats?> LoadSeatsAsync(Guid courseId, CancellationToken cancellationToken) =>
        CourseSeats
            .Include(s => s.Enrollments.Where(e => e.Status != EnrollmentStatus.Cancelled))
            .Include(s => s.Waitlist)
            .AsSplitQuery()
            .FirstOrDefaultAsync(s => s.Id == courseId, cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EnrollmentDbContext).Assembly);
        modelBuilder.AddOutboxAndInbox();
    }
}
