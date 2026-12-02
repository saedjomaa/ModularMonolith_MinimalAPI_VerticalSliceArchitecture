using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.Notifications.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261201231705_InitialNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "notifications");

        migrationBuilder.CreateTable(
            name: "InboxMessages",
            schema: "notifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Type = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ProcessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Attempts = table.Column<int>(type: "int", nullable: false),
                Error = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InboxMessages", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "MessageLog",
            schema: "notifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecipientEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Body = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MessageLog", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InboxMessages_ProcessedAt_OccurredAt",
            schema: "notifications",
            table: "InboxMessages",
            columns: new[] { "ProcessedAt", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_MessageLog_EnrollmentId",
            schema: "notifications",
            table: "MessageLog",
            column: "EnrollmentId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MessageLog_RecipientId_SentAt",
            schema: "notifications",
            table: "MessageLog",
            columns: new[] { "RecipientId", "SentAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "InboxMessages",
            schema: "notifications");

        migrationBuilder.DropTable(
            name: "MessageLog",
            schema: "notifications");
    }
}
