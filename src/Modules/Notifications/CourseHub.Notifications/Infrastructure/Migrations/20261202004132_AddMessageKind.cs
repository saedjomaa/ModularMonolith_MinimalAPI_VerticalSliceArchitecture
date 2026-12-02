using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.Notifications.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261202004132_AddMessageKind : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MessageLog_EnrollmentId",
            schema: "notifications",
            table: "MessageLog");

        migrationBuilder.AddColumn<string>(
            name: "Kind",
            schema: "notifications",
            table: "MessageLog",
            type: "nvarchar(40)",
            maxLength: 40,
            nullable: false,
            defaultValue: "EnrollmentConfirmed"); // every message logged before this migration was a confirmation

        migrationBuilder.CreateIndex(
            name: "IX_MessageLog_EnrollmentId_Kind",
            schema: "notifications",
            table: "MessageLog",
            columns: new[] { "EnrollmentId", "Kind" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MessageLog_EnrollmentId_Kind",
            schema: "notifications",
            table: "MessageLog");

        migrationBuilder.DropColumn(
            name: "Kind",
            schema: "notifications",
            table: "MessageLog");

        migrationBuilder.CreateIndex(
            name: "IX_MessageLog_EnrollmentId",
            schema: "notifications",
            table: "MessageLog",
            column: "EnrollmentId",
            unique: true);
    }
}
