using CourseHub.Billing.Domain;
using Microsoft.Extensions.Options;

namespace CourseHub.Billing.Infrastructure.Payments;

/// <summary>Charges money for an invoice. The only implementation is <see cref="FakePaymentGateway"/> (BIL-07).</summary>
internal interface IPaymentGateway
{
    /// <param name="idempotencyKey">A real gateway uses it to never charge the same attempt twice.</param>
    Task<PaymentOutcome> ChargeAsync(Guid idempotencyKey, decimal amount, bool simulateFailure, CancellationToken cancellationToken);
}

/*
 A fake payment gateway (BIL-07): no real money and no external service.
 It succeeds, unless the request asks for a failure (simulateFailure)
 or the setting Billing:FakeGatewayDeclinesAll is true.
 */
/// <summary>Fake gateway: succeeds unless the request asks for a failure or the settings decline everything.</summary>
internal sealed class FakePaymentGateway(IOptions<BillingOptions> options) : IPaymentGateway
{
    public Task<PaymentOutcome> ChargeAsync(Guid idempotencyKey, decimal amount, bool simulateFailure, CancellationToken cancellationToken)
    {
        if (simulateFailure || options.Value.FakeGatewayDeclinesAll)
        {
            return Task.FromResult(PaymentOutcome.Declined("Card declined (simulated by the fake gateway)."));
        }

        var reference = $"FAKE-{idempotencyKey.ToString("N")[..12].ToUpperInvariant()}";
        return Task.FromResult(PaymentOutcome.Success(reference));
    }
}
