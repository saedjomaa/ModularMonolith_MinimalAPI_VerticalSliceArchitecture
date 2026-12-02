using CourseHub.Notifications.Infrastructure;
using CourseHub.Notifications.Infrastructure.Sending;
using CourseHub.Shared;
using CourseHub.Shared.Endpoints;
using CourseHub.Shared.Infrastructure.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CourseHub.Notifications;

/*
 Notifications only listens: it consumes EnrollmentConfirmed and EnrollmentCancelled (inbox) and publishes nothing (no outbox).
 To write the message it asks Users for the student's email and name, and Courses for the course title.
 */
public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CourseHub")
            ?? throw new InvalidOperationException("Connection string 'CourseHub' is not configured.");

        services.AddDbContext<NotificationsDbContext>(options => options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, NotificationsDbContext.Schema)));

        services.AddHostedService<NotificationsDevelopmentMigrator>();
        services.AddSingleton<IMessageSender, FakeMessageSender>();
        services.AddScoped<StudentMessenger>();

        services.AddInbox<NotificationsDbContext>(typeof(NotificationsModule).Assembly);

        services.AddHandlersFrom(typeof(NotificationsModule).Assembly);
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationsModule(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/notifications")
            .WithTags("Notifications")
            .MapEndpointsFrom(typeof(NotificationsModule).Assembly);

        return app;
    }
}
