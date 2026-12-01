using System.Security.Claims;
using CourseHub.Billing.Domain;
using CourseHub.Billing.Infrastructure;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using CourseHub.Shared.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Billing.Features.GetInvoice;

/// <summary>One of the signed-in student's invoices, with every payment attempt.</summary>
internal static class GetInvoice
{
    internal sealed record AttemptItem(DateTimeOffset AttemptedAt, decimal Amount, bool Succeeded, string? GatewayReference, string? FailureReason);

    internal sealed record Response(
        Guid Id,
        Guid EnrollmentId,
        Guid CourseId,
        decimal Amount,
        string Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset DueAt,
        DateTimeOffset? PaidAt,
        DateTimeOffset? RefundableUntil,
        DateTimeOffset? RefundedAt,
        DateTimeOffset? ClosedAt,
        IReadOnlyList<AttemptItem> Attempts);

    internal sealed class Handler(BillingDbContext db) : IHandler
    {
        public async Task<Result<Response>> HandleAsync(Guid invoiceId, Guid studentId, CancellationToken cancellationToken)
        {
            var invoice = await db.Invoices
                .AsNoTracking()
                .Include(i => i.Attempts)
                .FirstOrDefaultAsync(i => i.Id == invoiceId && i.StudentId == studentId, cancellationToken);

            if (invoice is null)
            {
                return InvoiceErrors.NotFound;
            }

            return new Response(
                invoice.Id, invoice.EnrollmentId, invoice.CourseId, invoice.Amount, invoice.Status.ToString(),
                invoice.CreatedAt, invoice.DueAt, invoice.PaidAt,
                invoice.Status == InvoiceStatus.Paid ? invoice.RefundableUntil : null,
                invoice.RefundedAt, invoice.ClosedAt,
                [.. invoice.Attempts.OrderBy(a => a.AttemptedAt)
                    .Select(a => new AttemptItem(a.AttemptedAt, a.Amount, a.Succeeded, a.GatewayReference, a.FailureReason))]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapGet("/invoices/{invoiceId:guid}", async Task<Results<Ok<Response>, ProblemHttpResult>> (
                    Guid invoiceId, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(invoiceId, principal.GetUserId(), cancellationToken);
                    return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();
                })
                .RequireAuthorization(Policies.StudentOnly)
                .ProducesErrors(InvoiceErrors.NotFound)
                .WithName("GetInvoice")
                .WithSummary("Get my invoice with its payment attempts");
    }
}
