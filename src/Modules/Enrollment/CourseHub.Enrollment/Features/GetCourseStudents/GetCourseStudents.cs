using System.Security.Claims;
using CourseHub.Courses.Contracts;
using CourseHub.Enrollment.Domain;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using CourseHub.Shared.Results;
using CourseHub.Users.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Enrollment.Features.GetCourseStudents;

/// <summary>
/// The owning instructor sees the students enrolled in their course and its waitlist (ENR-07).
/// Ownership comes from <see cref="ICoursesApi"/>; names and contacts from <see cref="IUsersApi"/>.
/// </summary>
internal static class GetCourseStudents
{
    internal sealed record StudentItem(
        Guid EnrollmentId, Guid StudentId, string? FullName, string? Email, string? PhoneNumber, string Status, DateTimeOffset EnrolledAt);

    internal sealed record WaitlistItem(int Position, Guid StudentId, string? FullName, string? Email, DateTimeOffset JoinedAt);

    internal sealed record Response(
        Guid CourseId, string CourseTitle, int Capacity, int SeatsTaken,
        IReadOnlyList<StudentItem> Students, IReadOnlyList<WaitlistItem> Waitlist);

    internal sealed class Handler(EnrollmentDbContext db, ICoursesApi coursesApi, IUsersApi usersApi) : IHandler
    {
        public async Task<Result<Response>> HandleAsync(Guid courseId, Guid instructorId, CancellationToken cancellationToken)
        {
            var course = await coursesApi.GetCourseAsync(courseId, cancellationToken);
            if (course is null)
            {
                return EnrollmentErrors.CourseNotFound;
            }

            if (course.InstructorId != instructorId)
            {
                return EnrollmentErrors.NotCourseOwner; // ENR-07
            }

            var seats = await db.LoadSeatsAsync(courseId, cancellationToken);
            if (seats is null)
            {
                return new Response(course.Id, course.Title, course.Capacity, 0, [], []);
            }

            var active = seats.Enrollments.Where(e => e.Status != EnrollmentStatus.Cancelled).OrderBy(e => e.CreatedAt).ToList();
            var waitlist = seats.Waitlist;

            var userIds = active.Select(e => e.StudentId).Concat(waitlist.Select(w => w.StudentId)).Distinct().ToList();
            var users = (await usersApi.GetUsersAsync(userIds, cancellationToken)).ToDictionary(u => u.Id);

            var students = active
                .Select(e =>
                {
                    users.TryGetValue(e.StudentId, out var u);
                    return new StudentItem(e.Id, e.StudentId, u?.FullName, u?.Email, u?.PhoneNumber, e.Status.ToString(), e.CreatedAt);
                })
                .ToList();

            var queue = waitlist
                .Select((w, index) =>
                {
                    users.TryGetValue(w.StudentId, out var u);
                    return new WaitlistItem(index + 1, w.StudentId, u?.FullName, u?.Email, w.JoinedAt);
                })
                .ToList();

            return new Response(course.Id, course.Title, seats.Capacity, seats.SeatsTaken, students, queue);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapGet("/courses/{courseId:guid}/students", async Task<Results<Ok<Response>, ProblemHttpResult>> (
                    Guid courseId, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(courseId, principal.GetUserId(), cancellationToken);
                    return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();
                })
                .RequireAuthorization(Policies.InstructorOnly)
                .ProducesErrors(EnrollmentErrors.CourseNotFound, EnrollmentErrors.NotCourseOwner)
                .WithName("GetCourseStudents")
                .WithSummary("List the students and waitlist of my course (owning instructor only)");
    }
}
