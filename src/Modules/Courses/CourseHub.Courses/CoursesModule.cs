using CourseHub.Courses.Contracts;
using CourseHub.Courses.Infrastructure;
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

namespace CourseHub.Courses;

public static class CoursesModule
{
    public static IServiceCollection AddCoursesModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CourseHub")
            ?? throw new InvalidOperationException("Connection string 'CourseHub' is not configured.");

        services.AddDbContext<CoursesDbContext>((sp, options) => options
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, CoursesDbContext.Schema))
            .AddOutboxInterceptor<CoursesDbContext>(sp));

        services.AddHostedService<CoursesDevelopmentMigrator>();
        services.AddScoped<ICoursesApi, CoursesApi>();

        // Courses publishes CourseCapacityChanged; it consumes no events (no inbox).
        services.AddOutbox<CoursesDbContext, CoursesDomainEventMapper>();

        services.AddValidation();
        services.AddHandlersFrom(typeof(CoursesModule).Assembly);
        return services;
    }

    public static IEndpointRouteBuilder MapCoursesModule(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/courses")
            .WithTags("Courses")
            .MapEndpointsFrom(typeof(CoursesModule).Assembly);

        return app;
    }
}
