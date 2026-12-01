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

namespace CourseHub.Billing.Features.RefundInvoice;

/// <summary>The student refunds their paid invoice, within 14 days of payment only (BIL-05).</summary>
internal static class RefundInvoice
{
    internal sealed class Handler(BillingDbContext db, TimeProvider clock) : IHandler
    {
        public async Task<Result> HandleAsync(Guid invoiceId, Guid studentId, CancellationToken cancellationToken)
        {
            var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.StudentId == studentId, cancellationToken);
            if (invoice is null)
            {
                return InvoiceErrors.NotFound;
            }

            var refunded = invoice.Refund(clock.GetUtcNow());
            if (refunded.IsFailure)
            {
                return refunded;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return InvoiceErrors.ConcurrencyConflict;
            }

            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapPost("/invoices/{invoiceId:guid}/refund", async Task<Results<NoContent, ProblemHttpResult>> (
                    Guid invoiceId, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(invoiceId, principal.GetUserId(), cancellationToken);
                    return result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();
                })
                .RequireAuthorization(Policies.StudentOnly)
                .ProducesErrors(InvoiceErrors.NotFound, InvoiceErrors.NotPaid, InvoiceErrors.RefundWindowClosed, InvoiceErrors.ConcurrencyConflict)
                .WithName("RefundInvoice")
                .WithSummary("Refund my paid invoice (within 14 days of payment)");
    }
}
