using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sirh.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationPoliciesAndDispatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_notifications_RecipientEmployeeId_IsRead_CreatedAtUtc",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.AddColumn<bool>(
                name: "IsVisibleInApp",
                schema: "notifications",
                table: "notifications",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "notification_policies",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    InAppEnabled = table.Column<bool>(type: "bit", nullable: false),
                    EmailEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LeadDaysCsv = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NotifySubjectEmployee = table.Column<bool>(type: "bit", nullable: false),
                    TargetRoleCodesCsv = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SupportsLeadDays = table.Column<bool>(type: "bit", nullable: false),
                    SupportsTargetRoles = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_policies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "reminder_dispatches",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ReferenceEntity = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ThresholdDays = table.Column<int>(type: "int", nullable: false),
                    TargetDateUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DispatchedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reminder_dispatches", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notifications_RecipientEmployeeId_IsVisibleInApp_IsRead_CreatedAtUtc",
                schema: "notifications",
                table: "notifications",
                columns: new[] { "RecipientEmployeeId", "IsVisibleInApp", "IsRead", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_policies_EventType",
                schema: "notifications",
                table: "notification_policies",
                column: "EventType",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reminder_dispatches_EventType_ReferenceEntity_ReferenceId_ThresholdDays_TargetDateUtc",
                schema: "notifications",
                table: "reminder_dispatches",
                columns: new[] { "EventType", "ReferenceEntity", "ReferenceId", "ThresholdDays", "TargetDateUtc" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notification_policies",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "reminder_dispatches",
                schema: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_notifications_RecipientEmployeeId_IsVisibleInApp_IsRead_CreatedAtUtc",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "IsVisibleInApp",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_RecipientEmployeeId_IsRead_CreatedAtUtc",
                schema: "notifications",
                table: "notifications",
                columns: new[] { "RecipientEmployeeId", "IsRead", "CreatedAtUtc" });
        }
    }
}
