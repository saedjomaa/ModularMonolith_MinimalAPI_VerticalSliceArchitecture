using System.Security.Claims;
using CourseHub.Enrollment.Domain;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using CourseHub.Shared.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Enrollment.Features.CancelEnrollment;

/// <summary>
/// A student cancels their own enrollment (ENR-01). The seat goes to the first student
/// on the waitlist, who gets a Pending enrollment (ENR-04).
/// </summary>
internal static class CancelEnrollment
{
    internal sealed class Handler(SeatsWriter writer, EnrollmentDbContext db, TimeProvider clock) : IHandler
    {
        public async Task<Result> HandleAsync(Guid enrollmentId, Guid studentId, CancellationToken cancellationToken)
        {
            // Find the course of the student's enrollment (another student's enrollment looks "not found").
            var enrollment = await db.Enrollments
                .AsNoTracking()
                .Where(e => e.Id == enrollmentId && e.StudentId == studentId)
                .Select(e => new { e.CourseId, e.Status })
                .FirstOrDefaultAsync(cancellationToken);

            if (enrollment is null)
            {
                return EnrollmentErrors.EnrollmentNotFound;
            }

            if (enrollment.Status == EnrollmentStatus.Cancelled)
            {
                return EnrollmentErrors.AlreadyCancelled; // ENR-01
            }

            var result = await writer.ExecuteAsync<bool>(enrollment.CourseId, CancelSeat, cancellationToken);
            return result.IsSuccess ? Result.Success() : result.Error;

            // The change SeatsWriter applies (again on every retry).
            Task<Result<bool>> CancelSeat(CourseSeats? seats)
            {
                if (seats is null)
                {
                    return Task.FromResult<Result<bool>>(EnrollmentErrors.EnrollmentNotFound);
                }

                var cancelled = seats.Cancel(enrollmentId, studentId, clock.GetUtcNow());
                return Task.FromResult(cancelled.IsSuccess ? Result.Success(true) : Result.Failure<bool>(cancelled.Error));
            }
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapPost("/{enrollmentId:guid}/cancel", async Task<Results<NoContent, ProblemHttpResult>> (
                    Guid enrollmentId, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(enrollmentId, principal.GetUserId(), cancellationToken);
                    return result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();
                })
                .RequireAuthorization(Policies.StudentOnly)
                .ProducesErrors(EnrollmentErrors.EnrollmentNotFound, EnrollmentErrors.AlreadyCancelled, EnrollmentErrors.ConcurrencyConflict)
                .WithName("CancelEnrollment")
                .WithSummary("Cancel my enrollment; the seat goes to the first student on the waitlist");
    }
}
