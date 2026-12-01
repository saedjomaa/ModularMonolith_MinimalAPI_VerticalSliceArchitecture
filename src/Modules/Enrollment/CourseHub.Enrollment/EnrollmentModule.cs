using CourseHub.Enrollment.Infrastructure;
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

namespace CourseHub.Enrollment;

public static class EnrollmentModule
{
    public static IServiceCollection AddEnrollmentModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CourseHub")
            ?? throw new InvalidOperationException("Connection string 'CourseHub' is not configured.");

        services.AddDbContext<EnrollmentDbContext>((sp, options) => options
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, EnrollmentDbContext.Schema))
            .AddOutboxInterceptor<EnrollmentDbContext>(sp));

        services.AddHostedService<EnrollmentDevelopmentMigrator>();
        services.AddScoped<SeatsWriter>();

        // Publishes EnrollmentCreated/Confirmed/Cancelled (outbox).
        // Consumes CourseCapacityChanged and, from Phase 4B, PaymentSucceeded/Failed/Expired and RefundCompleted (inbox).
        services.AddOutbox<EnrollmentDbContext, EnrollmentDomainEventMapper>();
        services.AddInbox<EnrollmentDbContext>(typeof(EnrollmentModule).Assembly);

        services.AddValidation();
        services.AddHandlersFrom(typeof(EnrollmentModule).Assembly);
        return services;
    }

    public static IEndpointRouteBuilder MapEnrollmentModule(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/enrollments")
            .WithTags("Enrollment")
            .MapEndpointsFrom(typeof(EnrollmentModule).Assembly);

        return app;
    }
}
