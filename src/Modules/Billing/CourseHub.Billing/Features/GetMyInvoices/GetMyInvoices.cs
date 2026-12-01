using System.Security.Claims;
using CourseHub.Billing.Domain;
using CourseHub.Billing.Infrastructure;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Billing.Features.GetMyInvoices;

/// <summary>The signed-in student's invoices, newest first.</summary>
internal static class GetMyInvoices
{
    internal sealed record Item(
        Guid Id,
        Guid EnrollmentId,
        Guid CourseId,
        decimal Amount,
        string Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset DueAt,
        DateTimeOffset? PaidAt,
        DateTimeOffset? RefundableUntil);

    internal sealed class Handler(BillingDbContext db) : IHandler
    {
        public async Task<IReadOnlyList<Item>> HandleAsync(Guid studentId, CancellationToken cancellationToken)
        {
            var invoices = await db.Invoices
                .AsNoTracking()
                .Where(i => i.StudentId == studentId)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync(cancellationToken);

            return [.. invoices.Select(i => new Item(
                i.Id, i.EnrollmentId, i.CourseId, i.Amount, i.Status.ToString(), i.CreatedAt, i.DueAt, i.PaidAt,
                i.Status == InvoiceStatus.Paid ? i.RefundableUntil : null))];
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapGet("/invoices/mine", async Task<Ok<IReadOnlyList<Item>>> (
                    ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.HandleAsync(principal.GetUserId(), cancellationToken)))
                .RequireAuthorization(Policies.StudentOnly)
                .WithName("GetMyInvoices")
                .WithSummary("List my invoices (students only)");
    }
}
