using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediSenseAPIa.Migrations
{
    /// <inheritdoc />
    public partial class AlignWithUiDesign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DoctorNotifiedAt",
                table: "VitalReadings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "VitalReadings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrendAlert",
                table: "VitalReadings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AcceptedTermsAt",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Users",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConditionNameAr",
                table: "SkinScans",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoctorDiagnosis",
                table: "SkinScans",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DoctorNotifiedAt",
                table: "SkinScans",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Predictions",
                table: "SkinScans",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recommendation",
                table: "SkinScans",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewDecision",
                table: "SkinScans",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            // الأمراض المزمنة بقت قايمة JSON: النص القديم (زي "None") بيتحوّل لـ ["None"]، والفاضي لـ []
            migrationBuilder.Sql(
                "UPDATE [Patients] SET [ChronicConditions] = CASE " +
                "WHEN [ChronicConditions] IS NULL OR LTRIM(RTRIM([ChronicConditions])) = N'' THEN N'[]' " +
                "WHEN ISJSON([ChronicConditions]) = 1 THEN [ChronicConditions] " +
                "ELSE N'[\"' + STRING_ESCAPE(LEFT([ChronicConditions], 990), 'json') + N'\"]' END;");

            migrationBuilder.AlterColumn<string>(
                name: "ChronicConditions",
                table: "Patients",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]",
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BloodType",
                table: "Patients",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HandledAt",
                table: "Notifications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PatientId",
                table: "Notifications",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RiskLevel",
                table: "Notifications",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "EmailOtps",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "EmailVerification");

            migrationBuilder.AddColumn<string>(
                name: "Advice",
                table: "AssistantSessions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoctorDiagnosis",
                table: "AssistantSessions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DoctorNotifiedAt",
                table: "AssistantSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewDecision",
                table: "AssistantSessions",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Symptoms",
                table: "AssistantSessions",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            // الفحوصات القديمة ملهاش حالات محتملة: قايمة فاضية بدل null
            migrationBuilder.Sql("UPDATE [SkinScans] SET [Predictions] = N'[]' WHERE [Predictions] IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Phone",
                table: "Users",
                column: "Phone",
                unique: true,
                filter: "[Phone] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Phone",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DoctorNotifiedAt",
                table: "VitalReadings");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "VitalReadings");

            migrationBuilder.DropColumn(
                name: "TrendAlert",
                table: "VitalReadings");

            migrationBuilder.DropColumn(
                name: "AcceptedTermsAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ConditionNameAr",
                table: "SkinScans");

            migrationBuilder.DropColumn(
                name: "DoctorDiagnosis",
                table: "SkinScans");

            migrationBuilder.DropColumn(
                name: "DoctorNotifiedAt",
                table: "SkinScans");

            migrationBuilder.DropColumn(
                name: "Predictions",
                table: "SkinScans");

            migrationBuilder.DropColumn(
                name: "Recommendation",
                table: "SkinScans");

            migrationBuilder.DropColumn(
                name: "ReviewDecision",
                table: "SkinScans");

            migrationBuilder.DropColumn(
                name: "BloodType",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "HandledAt",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "PatientId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "RiskLevel",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "EmailOtps");

            migrationBuilder.DropColumn(
                name: "Advice",
                table: "AssistantSessions");

            migrationBuilder.DropColumn(
                name: "DoctorDiagnosis",
                table: "AssistantSessions");

            migrationBuilder.DropColumn(
                name: "DoctorNotifiedAt",
                table: "AssistantSessions");

            migrationBuilder.DropColumn(
                name: "ReviewDecision",
                table: "AssistantSessions");

            migrationBuilder.DropColumn(
                name: "Symptoms",
                table: "AssistantSessions");

            migrationBuilder.AlterColumn<string>(
                name: "ChronicConditions",
                table: "Patients",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");
        }
    }
}
