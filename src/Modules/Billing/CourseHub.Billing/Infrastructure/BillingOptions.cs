namespace CourseHub.Billing.Infrastructure;

/// <summary>Billing settings ("Billing" section in appsettings).</summary>
internal sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>How long an invoice can stay unpaid before it expires (BIL-04). Default 30 minutes.</summary>
    public TimeSpan PaymentTimeout { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>How often the PaymentTimeoutWorker looks for overdue invoices.</summary>
    public TimeSpan ExpiryCheckInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>When true, the fake gateway declines every payment (BIL-07).</summary>
    public bool FakeGatewayDeclinesAll { get; set; }
}
