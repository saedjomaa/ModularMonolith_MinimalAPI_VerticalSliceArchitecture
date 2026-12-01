using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CourseHub.Courses.Contracts;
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

namespace CourseHub.Enrollment.Features.EnrollInCourse;

/// <summary>
/// A student enrolls in a published course (ENR-06). They get a Pending seat if one is free (ENR-02),
/// otherwise a place on the waitlist (ENR-03). One active enrollment or waitlist entry per course (ENR-05).
/// </summary>
internal static class EnrollInCourse
{
    internal sealed record Request([Required] Guid CourseId);

    /// <param name="Outcome">"Enrolled" or "Waitlisted".</param>
    internal sealed record Response(string Outcome, Guid CourseId, Guid? EnrollmentId, string? Status, int? WaitlistPosition);

    internal sealed class Handler(SeatsWriter writer, ICoursesApi coursesApi, EnrollmentDbContext db, TimeProvider clock) : IHandler
    {
        public Task<Result<Response>> HandleAsync(Guid studentId, Request request, CancellationToken cancellationToken)
        {
            return writer.ExecuteAsync<Response>(request.CourseId, EnrollStudent, cancellationToken);

            // The change SeatsWriter applies (again on every retry).
            async Task<Result<Response>> EnrollStudent(CourseSeats? seats)
            {
                var now = clock.GetUtcNow();

                if (seats is null)
                {
                    // First enrollment for this course: create its seats from the course (ENR-06).
                    var course = await coursesApi.GetCourseAsync(request.CourseId, cancellationToken);
                    if (course is null)
                    {
                        return EnrollmentErrors.CourseNotFound;
                    }

                    if (!course.IsPublished)
                    {
                        return EnrollmentErrors.CourseNotPublished;
                    }

                    seats = CourseSeats.Create(course.Id, course.Capacity, now);
                    db.CourseSeats.Add(seats);
                }

                var enrolled = seats.Enroll(studentId, now);
                if (enrolled.IsFailure)
                {
                    return enrolled.Error;
                }

                var outcome = enrolled.Value;
                return outcome.IsWaitlisted
                    ? new Response("Waitlisted", seats.CourseId, null, null, outcome.WaitlistPosition)
                    : new Response("Enrolled", seats.CourseId, outcome.Enrollment!.Id, outcome.Enrollment.Status.ToString(), null);
            }
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapPost(string.Empty, async Task<Results<Ok<Response>, ProblemHttpResult>> (
                    Request request, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(principal.GetUserId(), request, cancellationToken);
                    return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();
                })
                .RequireAuthorization(Policies.StudentOnly)
                .ProducesErrors(
                    EnrollmentErrors.CourseNotFound, EnrollmentErrors.CourseNotPublished,
                    EnrollmentErrors.AlreadyEnrolled, EnrollmentErrors.AlreadyWaitlisted, EnrollmentErrors.ConcurrencyConflict)
                .WithName("EnrollInCourse")
                .WithSummary("Enroll in a course, or join its waitlist when it is full (students only)");
    }
}
