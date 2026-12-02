using CourseHub.Billing.Domain;

namespace CourseHub.UnitTests.Billing;

public sealed class InvoiceTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);
    private static readonly DateTimeOffset Created = TestClock.Now;

    private static Invoice NewInvoice(decimal amount = 100m) =>
        Invoice.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), amount, Created, Window).Value;

    private static Invoice PaidInvoice()
    {
        var invoice = NewInvoice();
        invoice.RecordPayment(PaymentOutcome.Success("FAKE-1"), Created.AddMinutes(1));
        invoice.ClearDomainEvents();
        return invoice;
    }

    [Fact]
    public void Create_ValidAmount_IsUnpaidWithDueTime() // BIL-01, BIL-04
    {
        var invoice = NewInvoice(120.5m);

        invoice.Status.ShouldBe(InvoiceStatus.Unpaid);
        invoice.Amount.ShouldBe(120.5m);
        invoice.DueAt.ShouldBe(Created + Window);
    }

    [Fact]
    public void Create_EveryInvoice_GetsTheSameWindow() // BIL-11: a promoted student's invoice is created the same way
    {
        var later = Created.AddHours(3);

        var invoice = Invoice.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 10m, later, Window).Value;

        (invoice.DueAt - invoice.CreatedAt).ShouldBe(Window);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1000000.01")]
    public void Create_InvalidAmount_Fails(string amount)
    {
        var result = Invoice.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Created, Window);

        result.Error.Code.ShouldBe(InvoiceErrors.InvalidAmount.Code);
    }

    [Fact]
    public void RecordPayment_Success_IsPaidAndRaisesEvent() // BIL-03, BIL-06
    {
        var invoice = NewInvoice();

        invoice.RecordPayment(PaymentOutcome.Success("FAKE-1"), Created.AddMinutes(5)).IsSuccess.ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.PaidAt.ShouldBe(Created.AddMinutes(5));
        invoice.Attempts.ShouldHaveSingleItem().Succeeded.ShouldBeTrue();
        invoice.DomainEvents.OfType<PaymentSucceededDomainEvent>().ShouldHaveSingleItem().Amount.ShouldBe(100m);
    }

    [Fact]
    public void RecordPayment_Declined_IsFailedAndRaisesEvent() // BIL-03, BIL-08
    {
        var invoice = NewInvoice();

        invoice.RecordPayment(PaymentOutcome.Declined("card declined"), Created.AddMinutes(5)).IsSuccess.ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Failed);
        invoice.Attempts.ShouldHaveSingleItem().FailureReason.ShouldBe("card declined");
        invoice.DomainEvents.OfType<PaymentFailedDomainEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RecordPayment_AlreadyPaid_Fails() // BIL-02
    {
        var invoice = PaidInvoice();

        invoice.RecordPayment(PaymentOutcome.Success("FAKE-2"), Created.AddMinutes(2)).Error.Code.ShouldBe(InvoiceErrors.AlreadyPaid.Code);
        invoice.Attempts.Count.ShouldBe(1);
    }

    [Fact]
    public void RecordPayment_AfterFailure_Fails() // BIL-03: a failed invoice is closed
    {
        var invoice = NewInvoice();
        invoice.RecordPayment(PaymentOutcome.Declined("no"), Created.AddMinutes(1));

        invoice.RecordPayment(PaymentOutcome.Success("FAKE-2"), Created.AddMinutes(2)).Error.Code.ShouldBe(InvoiceErrors.NotOpenDoc.Code);
    }

    [Fact]
    public void EnsurePayable_AfterDueTime_Fails() // BIL-04
    {
        var invoice = NewInvoice();

        invoice.EnsurePayable(Created + Window).Error.Code.ShouldBe(InvoiceErrors.PaymentWindowClosed.Code);
    }

    [Fact]
    public void Expire_Overdue_IsExpiredAndRaisesEvent() // BIL-04, BIL-08
    {
        var invoice = NewInvoice();

        invoice.Expire(Created + Window).IsSuccess.ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Expired);
        invoice.DomainEvents.OfType<PaymentExpiredDomainEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Expire_BeforeDueTime_Fails() // BIL-04
    {
        var invoice = NewInvoice();

        invoice.Expire(Created + Window - TimeSpan.FromSeconds(1)).Error.Code.ShouldBe(InvoiceErrors.NotOverdue.Code);
        invoice.Status.ShouldBe(InvoiceStatus.Unpaid);
    }

    [Fact]
    public void Expire_Paid_Fails() // BIL-02, BIL-04
    {
        var invoice = PaidInvoice();

        invoice.Expire(Created.AddDays(1)).IsFailure.ShouldBeTrue();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
    }

    [Fact]
    public void Refund_Within14Days_IsRefundedAndRaisesEvent() // BIL-05, BIL-09
    {
        var invoice = PaidInvoice();

        invoice.Refund(invoice.PaidAt!.Value.AddDays(14)).IsSuccess.ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Refunded);
        invoice.DomainEvents.OfType<RefundCompletedDomainEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Refund_After14Days_Fails() // BIL-05
    {
        var invoice = PaidInvoice();

        invoice.Refund(invoice.PaidAt!.Value.AddDays(14).AddSeconds(1)).Error.Code.ShouldBe(InvoiceErrors.RefundWindowClosed.Code);
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
    }

    [Fact]
    public void Refund_Unpaid_Fails() // BIL-05
    {
        NewInvoice().Refund(Created).Error.Code.ShouldBe(InvoiceErrors.NotPaid.Code);
    }

    [Fact]
    public void CancelIfUnpaid_Unpaid_IsCancelled() // BIL-10
    {
        var invoice = NewInvoice();

        invoice.CancelIfUnpaid(Created.AddMinutes(1)).ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Cancelled);
        invoice.EnsurePayable(Created.AddMinutes(2)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void CancelIfUnpaid_Paid_DoesNothing() // BIL-10 applies to unpaid invoices only
    {
        var invoice = PaidInvoice();

        invoice.CancelIfUnpaid(Created.AddMinutes(2)).ShouldBeFalse();

        invoice.Status.ShouldBe(InvoiceStatus.Paid);
    }
}
