using CourseHub.Enrollment.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CourseHub.Enrollment.Infrastructure.Configurations;

internal sealed class CourseSeatsConfiguration : IEntityTypeConfiguration<CourseSeats>
{
    public void Configure(EntityTypeBuilder<CourseSeats> builder)
    {
        builder.ToTable("CourseSeats");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("CourseId").ValueGeneratedNever();
        builder.Property(s => s.RowVersion).IsRowVersion(); // ENR-02 under concurrent requests

        builder.HasMany(s => s.Enrollments).WithOne().HasForeignKey(e => e.CourseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Waitlist).WithOne().HasForeignKey(w => w.CourseId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Enrollments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(s => s.Waitlist).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(s => s.CourseId);
        builder.Ignore(s => s.HasFreeSeat);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class StudentEnrollmentConfiguration : IEntityTypeConfiguration<StudentEnrollment>
{
    public void Configure(EntityTypeBuilder<StudentEnrollment> builder)
    {
        builder.ToTable("Enrollments");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Ignore(e => e.IsActive);

        // ENR-05 enforced by the database too: one active enrollment per student per course.
        builder.HasIndex(e => new { e.CourseId, e.StudentId })
            .IsUnique()
            .HasFilter("[Status] <> 'Cancelled'")
            .HasDatabaseName("UX_Enrollments_ActivePerStudent");

        builder.HasIndex(e => e.StudentId);
    }
}

internal sealed class WaitlistEntryConfiguration : IEntityTypeConfiguration<WaitlistEntry>
{
    public void Configure(EntityTypeBuilder<WaitlistEntry> builder)
    {
        builder.ToTable("WaitlistEntries");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();

        // ENR-05: one waitlist entry per student per course.
        builder.HasIndex(w => new { w.CourseId, w.StudentId }).IsUnique();
        builder.HasIndex(w => new { w.CourseId, w.JoinedAt });
        builder.HasIndex(w => w.StudentId);
    }
}
