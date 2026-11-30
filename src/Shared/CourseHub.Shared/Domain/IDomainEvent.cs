namespace CourseHub.Shared.Domain;

/*
  An empty (marker) interface that tags domain events: things that happened inside a single module.
 */
/// <summary>
/// Something that happened inside one module's domain. Never leaves the module;
/// use an <see cref="Events.IIntegrationEvent"/> to notify other modules.
/// </summary>
public interface IDomainEvent;
