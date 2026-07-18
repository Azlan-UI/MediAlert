using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediAlert.Migrations
{
    /// <inheritdoc />
    public partial class UpdateConsultationAndDoseSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ReminderSent",
                table: "Consultations",
                newName: "IsLinkOpened");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastReminderSentAt",
                table: "DoseSchedules",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReminderStage",
                table: "Consultations",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastReminderSentAt",
                table: "DoseSchedules");

            migrationBuilder.DropColumn(
                name: "ReminderStage",
                table: "Consultations");

            migrationBuilder.RenameColumn(
                name: "IsLinkOpened",
                table: "Consultations",
                newName: "ReminderSent");
        }
    }
}
