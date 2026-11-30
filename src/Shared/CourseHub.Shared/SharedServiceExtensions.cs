using System.Reflection;
using CourseHub.Shared.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CourseHub.Shared;

public static class SharedServiceExtensions
{
    /// <summary>Registers the building blocks used by every module.</summary>
    public static IServiceCollection AddSharedServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        // Integration events are delivered through each module's Outbox/Inbox (CourseHub.Shared.Infrastructure),
        // not through an in-memory bus.
        return services;
    }

    /*
     Handlers are registered automatically: AddIntegrationEventHandlersFrom(assembly) in SharedServiceExtensions.cs finds every handler in the module and registers it in DI. Each module calls it (through AddInbox) in its AddXModule method.
     */
    /// <summary>
    /// Registers every <see cref="IIntegrationEventHandler{TEvent}"/> found in <paramref name="assembly"/> as scoped.
    /// </summary>
    public static IServiceCollection AddIntegrationEventHandlersFrom(this IServiceCollection services, Assembly assembly)
    {
        var registrations = assembly.DefinedTypes
            .Where(type => type is { IsAbstract: false, IsInterface: false })
            .SelectMany(type => type.ImplementedInterfaces
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>))
                .Select(i => ServiceDescriptor.Scoped(i, type)));

        services.TryAddEnumerable(registrations);
        return services;
    }

    /*
     Slice handlers are registered automatically: every class that implements IHandler is registered as scoped under its own type,
     so the endpoint asks for it directly as a lambda parameter.
     */
    /// <summary>
    /// Registers every <see cref="Handlers.IHandler"/> found in <paramref name="assembly"/> as a scoped service of its own type.
    /// </summary>
    public static IServiceCollection AddHandlersFrom(this IServiceCollection services, Assembly assembly)
    {
        var handlerTypes = assembly.DefinedTypes
            .Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(Handlers.IHandler)));

        foreach (var type in handlerTypes)
        {
            services.TryAddScoped(type);
        }

        return services;
    }
}
