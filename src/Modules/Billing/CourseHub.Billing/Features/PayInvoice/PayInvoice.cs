using System.Security.Claims;
using CourseHub.Billing.Domain;
using CourseHub.Billing.Infrastructure;
using CourseHub.Billing.Infrastructure.Payments;
using CourseHub.Shared.Auth;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Handlers;
using CourseHub.Shared.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Billing.Features.PayInvoice;

/// <summary>
/// The student pays their invoice through the fake gateway (BIL-03, BIL-07).
/// A declined payment is a normal outcome (200, Outcome = "Failed"), not an error: the invoice becomes Failed.
/// An overdue invoice is expired on the spot and the payment is refused (BIL-04).
/// </summary>
internal static class PayInvoice
{
    /// <param name="SimulateFailure">Fake gateway only: true makes the payment be declined.</param>
    internal sealed record Request(bool SimulateFailure = false);

    /// <param name="Outcome">"Succeeded" or "Failed".</param>
    internal sealed record Response(string Outcome, string InvoiceStatus, string? GatewayReference, string? FailureReason);

    internal sealed class Handler(BillingDbContext db, IPaymentGateway gateway, TimeProvider clock) : IHandler
    {
        public async Task<Result<Response>> HandleAsync(Guid invoiceId, Guid studentId, Request request, CancellationToken cancellationToken)
        {
            // Someone else's invoice looks "not found".
            var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.StudentId == studentId, cancellationToken);
            if (invoice is null)
            {
                return InvoiceErrors.NotFound;
            }

            if (invoice.IsOverdue(clock.GetUtcNow()))
            {
                // BIL-04: the worker would expire it soon anyway; do it now and refuse the payment.
                invoice.Expire(clock.GetUtcNow());
                await SaveAsync(cancellationToken);
                return InvoiceErrors.PaymentWindowClosed;
            }

            var payable = invoice.EnsurePayable(clock.GetUtcNow());
            if (payable.IsFailure)
            {
                return payable.Error;
            }

            var outcome = await gateway.ChargeAsync(Guid.CreateVersion7(), invoice.Amount, request.SimulateFailure, cancellationToken);

            var recorded = invoice.RecordPayment(outcome, clock.GetUtcNow());
            if (recorded.IsFailure)
            {
                return recorded.Error;
            }

            var saved = await SaveAsync(cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error;
            }

            return new Response(
                outcome.Succeeded ? "Succeeded" : "Failed",
                invoice.Status.ToString(),
                outcome.GatewayReference,
                outcome.FailureReason);
        }

        private async Task<Result> SaveAsync(CancellationToken cancellationToken)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateConcurrencyException)
            {
                return InvoiceErrors.ConcurrencyConflict; // e.g. expired by the worker at the same moment
            }
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app) =>
            app.MapPost("/invoices/{invoiceId:guid}/pay", async Task<Results<Ok<Response>, ProblemHttpResult>> (
                    Guid invoiceId, Request request, ClaimsPrincipal principal, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(invoiceId, principal.GetUserId(), request, cancellationToken);
                    return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();
                })
                .RequireAuthorization(Policies.StudentOnly)
                .ProducesErrors(
                    InvoiceErrors.NotFound, InvoiceErrors.AlreadyPaid, InvoiceErrors.NotOpenDoc,
                    InvoiceErrors.PaymentWindowClosed, InvoiceErrors.ConcurrencyConflict)
                .WithName("PayInvoice")
                .WithSummary("Pay my invoice (fake gateway; set simulateFailure to test a declined payment)");
    }
}
