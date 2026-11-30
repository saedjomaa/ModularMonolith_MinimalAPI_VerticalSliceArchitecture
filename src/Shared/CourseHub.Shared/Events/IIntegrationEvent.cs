namespace CourseHub.Shared.Events;

/*
 Every event between modules implements this interface. Each event has a unique number (EventId), useful in logs and for preventing duplicate processing, and the time it happened (OccurredAt).
The actual events are written as records in the Contracts project of the module that publishes them. An example that Phase 4 will add:
public sealed record PaymentSucceeded(
    Guid EventId, DateTimeOffset OccurredAt,
    Guid EnrollmentId, Guid InvoiceId) : IIntegrationEvent;
 */
/// <summary>
/// An event published by one module for other modules. Declared as a record
/// in the publishing module's <c>Contracts</c> project.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }
}
