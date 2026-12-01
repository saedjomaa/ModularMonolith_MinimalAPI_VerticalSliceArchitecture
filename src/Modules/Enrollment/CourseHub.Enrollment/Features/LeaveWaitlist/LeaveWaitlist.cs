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

namespace CourseHub.Enrollment.Features.LeaveWaitlist;

/// <summary>A student leaves a course's waitlist (ENR-03).</summary>
internal static class LeaveWaitlist
{
    internal sealed class Handler(SeatsWriter writer, TimeProvider clock) : IHandler
    {
        public async Task<Result> HandleAsync(Guid courseId, Guid studentId, CancellationToken cancellationToken)
        {
            var result = await writer.ExecuteAsync<bool>(courseId, LeaveSeatWaitlist, cancellationToken);
            return result.IsSuccess ? Result.Success() : result.Error;

            // The change SeatsWriter applies (again on every retry).
            Task<Result<bool>> LeaveSeatWaitlist(CourseSeats? seats)
            {
                if (seats is null)
                {
                    return Task.FromResult<Result<bool>>(EnrollmentErrors.NotOnWaitlist);
                }

                var left = seats.LeaveWaitlist(studentId, clock.GetUtcNow());
                return Task.FromResult(left.IsSuccess ? Result.Success(true) : Result.Failure<bool>(left.Error));
            }
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapDelete("/waitlist/{courseId:guid}", async Task<Results<NoContent, ProblemHttpResult>> (
                    Guid courseId, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(courseId, principal.GetUserId(), cancellationToken);
                    return result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();
                })
                .RequireAuthorization(Policies.StudentOnly)
                .ProducesErrors(EnrollmentErrors.NotOnWaitlist, EnrollmentErrors.ConcurrencyConflict)
                .WithName("LeaveWaitlist")
                .WithSummary("Leave a course's waitlist");
    }
}
