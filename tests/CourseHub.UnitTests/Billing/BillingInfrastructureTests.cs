using CourseHub.Billing.Contracts.Events;
using CourseHub.Billing.Domain;
using CourseHub.Billing.Infrastructure;
using CourseHub.Billing.Infrastructure.Payments;
using Microsoft.Extensions.Options;

namespace CourseHub.UnitTests.Billing;

public sealed class BillingInfrastructureTests
{
    private static FakePaymentGateway Gateway(bool declinesAll = false) =>
        new(Options.Create(new BillingOptions { FakeGatewayDeclinesAll = declinesAll }));

    [Fact]
    public async Task FakeGateway_ByDefault_Succeeds() // BIL-07
    {
        var outcome = await Gateway().ChargeAsync(Guid.NewGuid(), 10m, simulateFailure: false, CancellationToken.None);

        outcome.Succeeded.ShouldBeTrue();
        outcome.GatewayReference.ShouldStartWith("FAKE-");
    }

    [Fact]
    public async Task FakeGateway_SimulateFailure_Declines() // BIL-07
    {
        var outcome = await Gateway().ChargeAsync(Guid.NewGuid(), 10m, simulateFailure: true, CancellationToken.None);

        outcome.Succeeded.ShouldBeFalse();
        outcome.FailureReason.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task FakeGateway_DeclinesAllSetting_Declines() // BIL-07: configurable to fail
    {
        var outcome = await Gateway(declinesAll: true).ChargeAsync(Guid.NewGuid(), 10m, simulateFailure: false, CancellationToken.None);

        outcome.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public void Mapper_PaymentSucceeded_CarriesEnrollmentAndCourse() // BIL-06: Enrollment needs both to find the seat
    {
        var invoiceId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();
        var courseId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var mapped = new BillingDomainEventMapper().Map(
            new PaymentSucceededDomainEvent(invoiceId, enrollmentId, courseId, studentId, 50m), Guid.NewGuid(), TestClock.Now);

        var integrationEvent = mapped.ShouldBeOfType<PaymentSucceeded>();
        integrationEvent.InvoiceId.ShouldBe(invoiceId);
        integrationEvent.EnrollmentId.ShouldBe(enrollmentId);
        integrationEvent.CourseId.ShouldBe(courseId);
        integrationEvent.StudentId.ShouldBe(studentId);
        integrationEvent.Amount.ShouldBe(50m);
    }

    [Fact]
    public void Mapper_EveryInvoiceEvent_LeavesTheModule() // BIL-06, BIL-08, BIL-09
    {
        var mapper = new BillingDomainEventMapper();
        Guid id = Guid.NewGuid();

        mapper.Map(new PaymentFailedDomainEvent(id, id, id, id, "no"), id, TestClock.Now).ShouldBeOfType<PaymentFailed>();
        mapper.Map(new PaymentExpiredDomainEvent(id, id, id, id), id, TestClock.Now).ShouldBeOfType<PaymentExpired>();
        mapper.Map(new RefundCompletedDomainEvent(id, id, id, id, 1m), id, TestClock.Now).ShouldBeOfType<RefundCompleted>();
    }
}
