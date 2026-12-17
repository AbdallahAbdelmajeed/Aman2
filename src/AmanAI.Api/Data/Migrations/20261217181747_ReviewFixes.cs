using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AmanAI.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReviewFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_DedupKey_Status",
                table: "Alerts");

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "SafeZones",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Patients",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Medications",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "EmergencyContacts",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "FailedAttempts",
                table: "DevicePairingCodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_PatientId_DedupKey_Open",
                table: "Alerts",
                columns: new[] { "PatientId", "DedupKey" },
                unique: true,
                filter: "\"DedupKey\" IS NOT NULL AND \"Status\" IN ('Open', 'Acknowledged')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_PatientId_DedupKey_Open",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "SafeZones");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Medications");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "EmergencyContacts");

            migrationBuilder.DropColumn(
                name: "FailedAttempts",
                table: "DevicePairingCodes");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_DedupKey_Status",
                table: "Alerts",
                columns: new[] { "DedupKey", "Status" });
        }
    }
}

