using CourseHub.Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CourseHub.Billing.Infrastructure.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Amount).HasPrecision(18, 2);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(i => i.RowVersion).IsRowVersion(); // pay vs. expire vs. refund at the same moment

        // One invoice per enrollment (ids only; no foreign keys across modules).
        builder.HasIndex(i => i.EnrollmentId).IsUnique();
        builder.HasIndex(i => i.StudentId);
        builder.HasIndex(i => new { i.Status, i.DueAt }); // the timeout worker's query

        builder.HasMany(i => i.Attempts).WithOne().HasForeignKey(a => a.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Attempts).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(i => i.RefundableUntil);
        builder.Ignore(i => i.DomainEvents);
    }
}

internal sealed class PaymentAttemptConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public void Configure(EntityTypeBuilder<PaymentAttempt> builder)
    {
        builder.ToTable("PaymentAttempts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Amount).HasPrecision(18, 2);
        builder.Property(a => a.GatewayReference).HasMaxLength(100);
        builder.Property(a => a.FailureReason).HasMaxLength(500);
    }
}
