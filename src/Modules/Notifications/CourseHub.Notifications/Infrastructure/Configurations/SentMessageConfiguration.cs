using CourseHub.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CourseHub.Notifications.Infrastructure.Configurations;

internal sealed class SentMessageConfiguration : IEntityTypeConfiguration<SentMessage>
{
    public void Configure(EntityTypeBuilder<SentMessage> builder)
    {
        builder.ToTable("MessageLog");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Kind).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(m => m.RecipientEmail).HasMaxLength(256).IsRequired();
        builder.Property(m => m.Subject).HasMaxLength(SentMessage.SubjectMaxLength).IsRequired();
        builder.Property(m => m.Body).HasMaxLength(SentMessage.BodyMaxLength).IsRequired();

        // One message of each kind per enrollment (ids only; no foreign keys across modules).
        builder.HasIndex(m => new { m.EnrollmentId, m.Kind }).IsUnique();
        builder.HasIndex(m => new { m.RecipientId, m.SentAt }); // GetMyMessages

        builder.Ignore(m => m.DomainEvents);
    }
}
