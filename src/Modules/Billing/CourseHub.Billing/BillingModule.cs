using CourseHub.Billing.Infrastructure;
using CourseHub.Billing.Infrastructure.Payments;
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

namespace CourseHub.Billing;

/*
 Phase 4B: Billing talks to other modules.
 - Publishes PaymentSucceeded / PaymentFailed / PaymentExpired / RefundCompleted (outbox).
 - Consumes EnrollmentCreated / EnrollmentCancelled (inbox, IntegrationEventHandlers folder).
 - Asks Courses for the course price through ICoursesApi (registered by the Courses module).
 */
public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CourseHub")
            ?? throw new InvalidOperationException("Connection string 'CourseHub' is not configured.");

        services.AddDbContext<BillingDbContext>((sp, options) => options
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, BillingDbContext.Schema))
            .AddOutboxInterceptor<BillingDbContext>(sp)); // 4B

        services.AddOptions<BillingOptions>().BindConfiguration(BillingOptions.SectionName);
        services.AddSingleton<IPaymentGateway, FakePaymentGateway>();

        services.AddHostedService<BillingDevelopmentMigrator>();
        services.AddHostedService<PaymentTimeoutWorker>();

        // 4B: the interaction with other modules.
        services.AddOutbox<BillingDbContext, BillingDomainEventMapper>();
        services.AddInbox<BillingDbContext>(typeof(BillingModule).Assembly);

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
