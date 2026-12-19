using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPractice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase3ChartAndAllergyProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PatientRegistrations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    PatientIdentityId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ChartRef = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    OperationalPhone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    RegisteredByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AllergyStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AllergyStatusSource = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AllergyStatusVerificationState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PatientRegistrations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PatientRegistrations_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PatientRegistrations_PatientIdentities_PatientIdentityId",
                        column: x => x.PatientIdentityId,
                        principalTable: "PatientIdentities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClinicPatientCareGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    PatientRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DentistProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    GrantedByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClinicPatientCareGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClinicPatientCareGrants_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClinicPatientCareGrants_DentistProfiles_DentistProfileId",
                        column: x => x.DentistProfileId,
                        principalTable: "DentistProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClinicPatientCareGrants_PatientRegistrations_PatientRegistrationId",
                        column: x => x.PatientRegistrationId,
                        principalTable: "PatientRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HistoryEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    PatientRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Statement = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    EnteredByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnteredByRole = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    VerificationState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SupersedesEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EffectiveAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    VerifiedByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerificationNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistoryEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HistoryEntries_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HistoryEntries_HistoryEntries_SupersedesEntryId",
                        column: x => x.SupersedesEntryId,
                        principalTable: "HistoryEntries",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_HistoryEntries_PatientRegistrations_PatientRegistrationId",
                        column: x => x.PatientRegistrationId,
                        principalTable: "PatientRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VerificationEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    PatientRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    HistoryEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AllergyRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SupersedesEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerificationState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    RegistrationVersion = table.Column<int>(type: "int", nullable: false),
                    ActorPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorRole = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    VerificationNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerificationEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VerificationEvents_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VerificationEvents_PatientRegistrations_PatientRegistrationId",
                        column: x => x.PatientRegistrationId,
                        principalTable: "PatientRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AllergyRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    PatientRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssertionType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Allergen = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReactionSummary = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReportedSeverityLabel = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Source = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    EnteredByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VerificationState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SupersedesAllergyRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EffectiveAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    VerifiedByPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerificationNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    HistoryEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllergyRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AllergyRecords_AllergyRecords_SupersedesAllergyRecordId",
                        column: x => x.SupersedesAllergyRecordId,
                        principalTable: "AllergyRecords",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AllergyRecords_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AllergyRecords_HistoryEntries_HistoryEntryId",
                        column: x => x.HistoryEntryId,
                        principalTable: "HistoryEntries",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AllergyRecords_PatientRegistrations_PatientRegistrationId",
                        column: x => x.PatientRegistrationId,
                        principalTable: "PatientRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AllergyRecords_ClinicId",
                table: "AllergyRecords",
                column: "ClinicId");

            migrationBuilder.CreateIndex(
                name: "IX_AllergyRecords_HistoryEntryId",
                table: "AllergyRecords",
                column: "HistoryEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_AllergyRecords_PatientRegistrationId_RecordedAtUtc",
                table: "AllergyRecords",
                columns: new[] { "PatientRegistrationId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AllergyRecords_SupersedesAllergyRecordId",
                table: "AllergyRecords",
                column: "SupersedesAllergyRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_ClinicPatientCareGrants_ClinicId_PatientRegistrationId_DentistProfileId",
                table: "ClinicPatientCareGrants",
                columns: new[] { "ClinicId", "PatientRegistrationId", "DentistProfileId" },
                unique: true,
                filter: "[Status] = N'Active' AND [RevokedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClinicPatientCareGrants_DentistProfileId",
                table: "ClinicPatientCareGrants",
                column: "DentistProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_ClinicPatientCareGrants_PatientRegistrationId",
                table: "ClinicPatientCareGrants",
                column: "PatientRegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_HistoryEntries_ClinicId",
                table: "HistoryEntries",
                column: "ClinicId");

            migrationBuilder.CreateIndex(
                name: "IX_HistoryEntries_PatientRegistrationId_RecordedAtUtc",
                table: "HistoryEntries",
                columns: new[] { "PatientRegistrationId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_HistoryEntries_SupersedesEntryId",
                table: "HistoryEntries",
                column: "SupersedesEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_PatientRegistrations_ClinicId_ChartRef",
                table: "PatientRegistrations",
                columns: new[] { "ClinicId", "ChartRef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PatientRegistrations_ClinicId_PatientIdentityId",
                table: "PatientRegistrations",
                columns: new[] { "ClinicId", "PatientIdentityId" },
                unique: true,
                filter: "[PatientIdentityId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PatientRegistrations_PatientIdentityId",
                table: "PatientRegistrations",
                column: "PatientIdentityId");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationEvents_ClinicId",
                table: "VerificationEvents",
                column: "ClinicId");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationEvents_PatientRegistrationId_Id",
                table: "VerificationEvents",
                columns: new[] { "PatientRegistrationId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AllergyRecords");

            migrationBuilder.DropTable(
                name: "ClinicPatientCareGrants");

            migrationBuilder.DropTable(
                name: "VerificationEvents");

            migrationBuilder.DropTable(
                name: "HistoryEntries");

            migrationBuilder.DropTable(
                name: "PatientRegistrations");
        }
    }
}
