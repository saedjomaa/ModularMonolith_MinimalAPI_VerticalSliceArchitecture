using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared;
using CourseHub.Shared.Endpoints;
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

        services.AddDbContext<EnrollmentDbContext>(options => options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, EnrollmentDbContext.Schema)));

        services.AddHostedService<EnrollmentDevelopmentMigrator>();
        services.AddScoped<SeatsWriter>();
        services.AddScoped<EnrollmentEventPublisher>();

        services.AddValidation();
        services.AddHandlersFrom(typeof(EnrollmentModule).Assembly);
        services.AddIntegrationEventHandlersFrom(typeof(EnrollmentModule).Assembly);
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
