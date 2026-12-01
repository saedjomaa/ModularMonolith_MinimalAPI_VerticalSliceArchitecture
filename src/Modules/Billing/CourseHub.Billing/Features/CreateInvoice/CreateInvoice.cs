using System.ComponentModel.DataAnnotations;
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
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CourseHub.Billing.Features.CreateInvoice;

/*
 TEMPORARY (Phase 4A only), and mapped in Development only.
 In Phase 4A nothing creates invoices yet, because Billing doesn't talk to Enrollment.
 This endpoint lets you create one by hand to try paying, refunding and expiring.
 Phase 4B deletes this slice: invoices will be created from the EnrollmentCreated event.
 */
/// <summary>TEMPORARY (Phase 4A, Development only): create an invoice by hand. Replaced in Phase 4B by the EnrollmentCreated handler.</summary>
internal static class CreateInvoice
{
    internal sealed record Request(
        [Required] Guid EnrollmentId,
        [Required] Guid CourseId,
        [Required] Guid StudentId,
        [Range(Invoice.MinAmount, Invoice.MaxAmount)] decimal Amount);

    internal sealed record Response(Guid Id, DateTimeOffset DueAt);

    internal sealed class Handler(BillingDbContext db, IOptions<BillingOptions> options, TimeProvider clock) : IHandler
    {
        public async Task<Result<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (await db.Invoices.AnyAsync(i => i.EnrollmentId == request.EnrollmentId, cancellationToken))
            {
                return InvoiceErrors.DuplicateEnrollment;
            }

            var created = Invoice.Create(
                request.EnrollmentId, request.CourseId, request.StudentId, request.Amount,
                clock.GetUtcNow(), options.Value.PaymentTimeout);

            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Invoices.Add(created.Value);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                return InvoiceErrors.DuplicateEnrollment;
            }

            return new Response(created.Value.Id, created.Value.DueAt);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void Map(IEndpointRouteBuilder app)
        {
            if (!app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
            {
                return; // never exposed outside Development
            }

            app.MapPost("/invoices", async Task<Results<Created<Response>, ProblemHttpResult>> (
                    Request request, Handler handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(request, cancellationToken);
                    return result.IsSuccess
                        ? TypedResults.Created($"/billing/invoices/{result.Value.Id}", result.Value)
                        : result.ToProblem();
                })
                .RequireAuthorization(Policies.InstructorOnly)
                .ProducesErrors(InvoiceErrors.InvalidAmount, InvoiceErrors.DuplicateEnrollment)
                .WithName("CreateInvoice")
                .WithSummary("TEMPORARY (Phase 4A, Development only): create an invoice by hand");
        }
    }
}
