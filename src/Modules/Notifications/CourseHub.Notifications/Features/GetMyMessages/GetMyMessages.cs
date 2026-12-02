using System.Security.Claims;
using CourseHub.Notifications.Infrastructure;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Notifications.Features.GetMyMessages;

/// <summary>The messages sent to the signed-in user, newest first (NTF-02).</summary>
internal static class GetMyMessages
{
    /// <param name="Kind">"EnrollmentConfirmed" or "EnrollmentCancelled".</param>
    internal sealed record Item(Guid Id, string Kind, string Subject, string Body, string SentTo, DateTimeOffset SentAt, Guid EnrollmentId);

    internal sealed class Handler(NotificationsDbContext db) : IHandler
    {
        public async Task<IReadOnlyList<Item>> HandleAsync(Guid userId, CancellationToken cancellationToken)
        {
            var messages = await db.MessageLog
                .AsNoTracking()
                .Where(m => m.RecipientId == userId)
                .OrderByDescending(m => m.SentAt)
                .ToListAsync(cancellationToken);

            return [.. messages.Select(m => new Item(m.Id, m.Kind.ToString(), m.Subject, m.Body, m.RecipientEmail, m.SentAt, m.EnrollmentId))];
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapGet("/mine", async Task<Ok<IReadOnlyList<Item>>> (
                    ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.HandleAsync(principal.GetUserId(), cancellationToken)))
                .RequireAuthorization()
                .WithName("GetMyMessages")
                .WithSummary("List the messages sent to me");
    }
}
