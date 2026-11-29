using System.Security.Claims;
using CourseHub.Courses.Contracts;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Enrollment.Features.GetMyEnrollments;

/// <summary>The signed-in student's enrollments (all statuses) and waitlist positions. Course titles come from <see cref="ICoursesApi"/>.</summary>
internal static class GetMyEnrollments
{
    internal sealed record EnrollmentItem(
        Guid EnrollmentId,
        Guid CourseId,
        string? CourseTitle,
        string Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset? ConfirmedAt,
        DateTimeOffset? CancelledAt);

    internal sealed record WaitlistItem(Guid CourseId, string? CourseTitle, int Position, DateTimeOffset JoinedAt);

    internal sealed record Response(IReadOnlyList<EnrollmentItem> Enrollments, IReadOnlyList<WaitlistItem> Waitlist);

    internal sealed class Handler(EnrollmentDbContext db, ICoursesApi coursesApi) : IHandler
    {
        public async Task<Response> HandleAsync(Guid studentId, CancellationToken cancellationToken)
        {
            var enrollments = await db.Enrollments
                .AsNoTracking()
                .Where(e => e.StudentId == studentId)
                .OrderByDescending(e => e.CreatedAt)
                .ToListAsync(cancellationToken);

            var myWaitlistCourses = await db.WaitlistEntries
                .AsNoTracking()
                .Where(w => w.StudentId == studentId)
                .Select(w => w.CourseId)
                .ToListAsync(cancellationToken);

            // Load those courses' whole waitlists and order them exactly like CourseSeats.Waitlist (FIFO):
            // SQL Server sorts uniqueidentifier differently from .NET, so the tie-break is done in memory.
            var entries = await db.WaitlistEntries
                .AsNoTracking()
                .Where(w => myWaitlistCourses.Contains(w.CourseId))
                .ToListAsync(cancellationToken);

            var waitlist = entries
                .GroupBy(w => w.CourseId)
                .Select(course =>
                {
                    var ordered = course.OrderBy(w => w.JoinedAt).ThenBy(w => w.Id).ToList();
                    var index = ordered.FindIndex(w => w.StudentId == studentId);
                    return (CourseId: course.Key, Position: index + 1, ordered[index].JoinedAt);
                })
                .ToList();

            var courseIds = enrollments.Select(e => e.CourseId).Concat(waitlist.Select(w => w.CourseId)).Distinct().ToList();
            var titles = (await coursesApi.GetCoursesAsync(courseIds, cancellationToken)).ToDictionary(c => c.Id, c => c.Title);

            return new Response(
                [.. enrollments.Select(e => new EnrollmentItem(
                    e.Id, e.CourseId, titles.GetValueOrDefault(e.CourseId), e.Status.ToString(), e.CreatedAt, e.ConfirmedAt, e.CancelledAt))],
                [.. waitlist.Select(w => new WaitlistItem(w.CourseId, titles.GetValueOrDefault(w.CourseId), w.Position, w.JoinedAt))]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapGet("/mine", async Task<Ok<Response>> (
                    ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.HandleAsync(principal.GetUserId(), cancellationToken)))
                .RequireAuthorization(Policies.StudentOnly)
                .WithName("GetMyEnrollments")
                .WithSummary("List my enrollments and waitlist positions (students only)");
    }
}
