using CourseHub.Billing;
using CourseHub.Courses;
using CourseHub.Enrollment;
using CourseHub.Notifications;
using CourseHub.Shared;
using CourseHub.Shared.Infrastructure.Messaging;
using CourseHub.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace CourseHub.ArchitectureTests;

/// <summary>Messaging rules from docs/Architecture.md §4 (Outbox / Inbox).</summary>
public sealed class MessagingTests
{
    /// <summary>
    /// A DbContext that has OutboxMessages but no OutboxInterceptor would silently never publish its domain events.
    /// Builds the real module registrations (no database connection) and inspects each DbContext's options.
    /// </summary>
    [Fact]
    public void EveryDbContextWithAnOutbox_HasTheOutboxInterceptor()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:CourseHub"] = "Server=(localdb)\\MSSQLLocalDB;Database=ArchitectureTests;Trusted_Connection=True"
            })
            .Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSharedServices()
            .AddUsersModule(configuration)
            .AddCoursesModule(configuration)
            .AddEnrollmentModule(configuration)
            .AddBillingModule(configuration)
            .AddNotificationsModule(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var contextTypes = Modules.Main.Values
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsAbstract: false } && typeof(DbContext).IsAssignableFrom(type));

        var checkedContexts = new List<string>();
        foreach (var contextType in contextTypes)
        {
            var db = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
            if (db.Model.FindEntityType(typeof(OutboxMessage)) is null)
            {
                continue; // this module publishes nothing
            }

            var interceptors = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()?.Interceptors ?? [];
            interceptors
                .Any(i => i.GetType().IsGenericType && i.GetType().GetGenericTypeDefinition() == typeof(OutboxInterceptor<>))
                .ShouldBeTrue($"{contextType.Name} has an outbox but no OutboxInterceptor (call AddOutboxInterceptor<T>(sp) in AddDbContext)");

            checkedContexts.Add(contextType.Name);
        }

        checkedContexts.ShouldContain("CoursesDbContext");
        checkedContexts.ShouldContain("EnrollmentDbContext");
    }
}
