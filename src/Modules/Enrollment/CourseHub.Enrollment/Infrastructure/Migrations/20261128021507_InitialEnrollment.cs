using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.Enrollment.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261128021507_InitialEnrollment : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "enrollment");

        migrationBuilder.CreateTable(
            name: "CourseSeats",
            schema: "enrollment",
            columns: table => new
            {
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Capacity = table.Column<int>(type: "int", nullable: false),
                SeatsTaken = table.Column<int>(type: "int", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Version = table.Column<long>(type: "bigint", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CourseSeats", x => x.CourseId);
            });

        migrationBuilder.CreateTable(
            name: "Enrollments",
            schema: "enrollment",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ConfirmedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Enrollments", x => x.Id);
                table.ForeignKey(
                    name: "FK_Enrollments_CourseSeats_CourseId",
                    column: x => x.CourseId,
                    principalSchema: "enrollment",
                    principalTable: "CourseSeats",
                    principalColumn: "CourseId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WaitlistEntries",
            schema: "enrollment",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                JoinedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WaitlistEntries", x => x.Id);
                table.ForeignKey(
                    name: "FK_WaitlistEntries_CourseSeats_CourseId",
                    column: x => x.CourseId,
                    principalSchema: "enrollment",
                    principalTable: "CourseSeats",
                    principalColumn: "CourseId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Enrollments_StudentId",
            schema: "enrollment",
            table: "Enrollments",
            column: "StudentId");

        migrationBuilder.CreateIndex(
            name: "UX_Enrollments_ActivePerStudent",
            schema: "enrollment",
            table: "Enrollments",
            columns: new[] { "CourseId", "StudentId" },
            unique: true,
            filter: "[Status] <> 'Cancelled'");

        migrationBuilder.CreateIndex(
            name: "IX_WaitlistEntries_CourseId_JoinedAt",
            schema: "enrollment",
            table: "WaitlistEntries",
            columns: new[] { "CourseId", "JoinedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_WaitlistEntries_CourseId_StudentId",
            schema: "enrollment",
            table: "WaitlistEntries",
            columns: new[] { "CourseId", "StudentId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WaitlistEntries_StudentId",
            schema: "enrollment",
            table: "WaitlistEntries",
            column: "StudentId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Enrollments",
            schema: "enrollment");

        migrationBuilder.DropTable(
            name: "WaitlistEntries",
            schema: "enrollment");

        migrationBuilder.DropTable(
            name: "CourseSeats",
            schema: "enrollment");
    }
}
