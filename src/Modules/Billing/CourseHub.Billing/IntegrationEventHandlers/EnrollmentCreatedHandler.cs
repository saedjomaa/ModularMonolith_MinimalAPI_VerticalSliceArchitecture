using CourseHub.Billing.Domain;
using CourseHub.Billing.Infrastructure;
using CourseHub.Courses.Contracts;
using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Shared.Events;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CourseHub.Billing.IntegrationEventHandlers;

/*
 Phase 4B — Enrollment → Billing.
 A new Pending enrollment (direct, or promoted from the waitlist) needs an invoice for the course price (BIL-01).
 The price comes from the Courses module through ICoursesApi (a query, not an event).
 Every invoice gets the same payment window from creation, promoted students included (BIL-11).
 Idempotent: the inbox may run this twice for the same event, so an existing invoice for the enrollment is kept.
 */
/// <summary>Enrollment → Billing: creates the invoice for a new Pending enrollment (BIL-01, BIL-11).</summary>
internal sealed class EnrollmentCreatedHandler(
    BillingDbContext db,
    ICoursesApi courses,
    IOptions<BillingOptions> options,
    TimeProvider clock) : IIntegrationEventHandler<EnrollmentCreated>
{
    public async Task HandleAsync(EnrollmentCreated integrationEvent, CancellationToken cancellationToken)
    {
        if (await db.Invoices.AnyAsync(i => i.EnrollmentId == integrationEvent.EnrollmentId, cancellationToken))
        {
            return; // already handled
        }

        // Query to another module: the course price (BIL-01). A published course always has one (CRS-03).
        var course = await courses.GetCourseAsync(integrationEvent.CourseId, cancellationToken);
        if (course?.Price is not { } price)
        {
            // Throwing makes the inbox retry, then keep the message with its error.
            throw new InvalidOperationException($"Course {integrationEvent.CourseId} was not found or has no price.");
        }

        var created = Invoice.Create(
            integrationEvent.EnrollmentId, integrationEvent.CourseId, integrationEvent.StudentId, price,
            clock.GetUtcNow(), options.Value.PaymentTimeout);

        if (created.IsFailure)
        {
            throw new InvalidOperationException(created.Error.Description);
        }

        db.Invoices.Add(created.Value);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Unique EnrollmentId: a parallel run already created it.
        }
    }
}
