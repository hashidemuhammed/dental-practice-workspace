using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPractice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase4EncounterWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Encounters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    PatientRegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwningDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CareGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Encounters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Encounters_ClinicPatientCareGrants_CareGrantId",
                        column: x => x.CareGrantId,
                        principalTable: "ClinicPatientCareGrants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Encounters_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Encounters_DentistProfiles_OwningDentistId",
                        column: x => x.OwningDentistId,
                        principalTable: "DentistProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Encounters_PatientRegistrations_PatientRegistrationId",
                        column: x => x.PatientRegistrationId,
                        principalTable: "PatientRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EncounterRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionNumber = table.Column<int>(type: "int", nullable: false),
                    SourceState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Findings = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    PatientInstructions = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CorrectionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AuthorDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContentHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExpectedVersion = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SupersedesRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EncounterRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EncounterRevisions_EncounterRevisions_SupersedesRevisionId",
                        column: x => x.SupersedesRevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EncounterRevisions_Encounters_EncounterId",
                        column: x => x.EncounterId,
                        principalTable: "Encounters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PrescriptionDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AuthorDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicianNotes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CorrectionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    ContentHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrescriptionDrafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrescriptionDrafts_EncounterRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrescriptionDrafts_Encounters_EncounterId",
                        column: x => x.EncounterId,
                        principalTable: "Encounters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ApprovalSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrescriptionDraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorizedDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewedHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ApprovalSnapshots_EncounterRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApprovalSnapshots_Encounters_EncounterId",
                        column: x => x.EncounterId,
                        principalTable: "Encounters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApprovalSnapshots_PrescriptionDrafts_PrescriptionDraftId",
                        column: x => x.PrescriptionDraftId,
                        principalTable: "PrescriptionDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClinicianMedicationLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrescriptionDraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LineOrder = table.Column<int>(type: "int", nullable: false),
                    SyntheticMedicationCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SyntheticMedicationName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Dose = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Frequency = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Duration = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Route = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Instructions = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClinicianMedicationLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClinicianMedicationLines_PrescriptionDrafts_PrescriptionDraftId",
                        column: x => x.PrescriptionDraftId,
                        principalTable: "PrescriptionDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PrescriptionValidationFlags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrescriptionDraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FieldKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Severity = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    MessageCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    IsResolved = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrescriptionValidationFlags", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrescriptionValidationFlags_PrescriptionDrafts_PrescriptionDraftId",
                        column: x => x.PrescriptionDraftId,
                        principalTable: "PrescriptionDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AmendmentLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NewRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalApprovalSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CorrectionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedByDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AmendmentLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AmendmentLinks_ApprovalSnapshots_OriginalApprovalSnapshotId",
                        column: x => x.OriginalApprovalSnapshotId,
                        principalTable: "ApprovalSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AmendmentLinks_EncounterRevisions_NewRevisionId",
                        column: x => x.NewRevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AmendmentLinks_EncounterRevisions_OriginalRevisionId",
                        column: x => x.OriginalRevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AmendmentLinks_NewRevisionId",
                table: "AmendmentLinks",
                column: "NewRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_AmendmentLinks_OriginalApprovalSnapshotId",
                table: "AmendmentLinks",
                column: "OriginalApprovalSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_AmendmentLinks_OriginalRevisionId_NewRevisionId",
                table: "AmendmentLinks",
                columns: new[] { "OriginalRevisionId", "NewRevisionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalSnapshots_EncounterId",
                table: "ApprovalSnapshots",
                column: "EncounterId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalSnapshots_PrescriptionDraftId",
                table: "ApprovalSnapshots",
                column: "PrescriptionDraftId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalSnapshots_RevisionId_PrescriptionDraftId",
                table: "ApprovalSnapshots",
                columns: new[] { "RevisionId", "PrescriptionDraftId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClinicianMedicationLines_PrescriptionDraftId_LineOrder",
                table: "ClinicianMedicationLines",
                columns: new[] { "PrescriptionDraftId", "LineOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EncounterRevisions_ContentHash",
                table: "EncounterRevisions",
                column: "ContentHash");

            migrationBuilder.CreateIndex(
                name: "IX_EncounterRevisions_EncounterId_RevisionNumber",
                table: "EncounterRevisions",
                columns: new[] { "EncounterId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EncounterRevisions_SupersedesRevisionId",
                table: "EncounterRevisions",
                column: "SupersedesRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_Encounters_CareGrantId",
                table: "Encounters",
                column: "CareGrantId");

            migrationBuilder.CreateIndex(
                name: "IX_Encounters_ClinicId_PatientRegistrationId_CreatedAtUtc",
                table: "Encounters",
                columns: new[] { "ClinicId", "PatientRegistrationId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Encounters_OwningDentistId",
                table: "Encounters",
                column: "OwningDentistId");

            migrationBuilder.CreateIndex(
                name: "IX_Encounters_PatientRegistrationId",
                table: "Encounters",
                column: "PatientRegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_PrescriptionDrafts_EncounterId_RevisionId",
                table: "PrescriptionDrafts",
                columns: new[] { "EncounterId", "RevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PrescriptionDrafts_RevisionId",
                table: "PrescriptionDrafts",
                column: "RevisionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrescriptionValidationFlags_PrescriptionDraftId_FieldKey",
                table: "PrescriptionValidationFlags",
                columns: new[] { "PrescriptionDraftId", "FieldKey" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE TRIGGER [TR_ApprovalSnapshots_Immutable]
                ON [ApprovalSnapshots]
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    RAISERROR ('ApprovalSnapshots are append-only and immutable.', 16, 1);
                    ROLLBACK TRANSACTION;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [TR_ApprovalSnapshots_Immutable];");
            migrationBuilder.DropTable(
                name: "AmendmentLinks");

            migrationBuilder.DropTable(
                name: "ClinicianMedicationLines");

            migrationBuilder.DropTable(
                name: "PrescriptionValidationFlags");

            migrationBuilder.DropTable(
                name: "ApprovalSnapshots");

            migrationBuilder.DropTable(
                name: "PrescriptionDrafts");

            migrationBuilder.DropTable(
                name: "EncounterRevisions");

            migrationBuilder.DropTable(
                name: "Encounters");
        }
    }
}
