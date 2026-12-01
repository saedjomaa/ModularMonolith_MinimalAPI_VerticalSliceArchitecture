using CourseHub.Billing.Infrastructure;
using CourseHub.Billing.Infrastructure.Payments;
using CourseHub.Shared;
using CourseHub.Shared.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CourseHub.Billing;

/*
 Phase 4A: Billing on its own. It references no other module's Contracts,
 publishes no integration events (no outbox) and handles none (no inbox).
 Phase 4B adds the interaction: AddOutbox / AddInbox, ICoursesApi, and the event handlers.
 */
public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CourseHub")
            ?? throw new InvalidOperationException("Connection string 'CourseHub' is not configured.");

        services.AddDbContext<BillingDbContext>(options => options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, BillingDbContext.Schema)));

        services.AddOptions<BillingOptions>().BindConfiguration(BillingOptions.SectionName);
        services.AddSingleton<IPaymentGateway, FakePaymentGateway>();

        services.AddHostedService<BillingDevelopmentMigrator>();
        services.AddHostedService<PaymentTimeoutWorker>();

        services.AddValidation();
        services.AddHandlersFrom(typeof(BillingModule).Assembly);
        return services;
    }

    public static IEndpointRouteBuilder MapBillingModule(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/billing")
            .WithTags("Billing")
            .MapEndpointsFrom(typeof(BillingModule).Assembly);

        return app;
    }
}
