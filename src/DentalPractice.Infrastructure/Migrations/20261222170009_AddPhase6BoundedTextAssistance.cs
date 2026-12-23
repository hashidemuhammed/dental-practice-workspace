using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPractice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase6BoundedTextAssistance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AssistanceProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    EndpointRef = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    SecretRef = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    PolicyVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    MedicationLiteralTransferEnabled = table.Column<bool>(type: "bit", nullable: false),
                    TimeoutSeconds = table.Column<int>(type: "int", nullable: false),
                    MaxInputChars = table.Column<int>(type: "int", nullable: false),
                    MaxOutputChars = table.Column<int>(type: "int", nullable: false),
                    MaxRunsPerEncounter = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistanceProfiles", x => x.Id);
                    table.CheckConstraint("CK_AssistanceProfiles_Budgets", "[TimeoutSeconds] BETWEEN 1 AND 120 AND [MaxInputChars] BETWEEN 1 AND 4000 AND [MaxOutputChars] BETWEEN 1 AND 6000 AND [MaxRunsPerEncounter] BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_AssistanceProfiles_Provider", "[Provider] IN (N'fixture', N'gemini')");
                    table.ForeignKey(
                        name: "FK_AssistanceProfiles_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssistanceRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterVersion = table.Column<int>(type: "int", nullable: false),
                    SourceRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceRevisionNumber = table.Column<int>(type: "int", nullable: false),
                    SourceTextHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SourceLocale = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    TaskType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    InputScope = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ConfirmedByDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConfirmedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    PolicyVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BudgetSnapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    LatencyMs = table.Column<int>(type: "int", nullable: true),
                    RedactedErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    OutOfScopeAttemptCount = table.Column<int>(type: "int", nullable: false),
                    AbstentionCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistanceRuns", x => x.Id);
                    table.CheckConstraint("CK_AssistanceRuns_Metrics", "[OutOfScopeAttemptCount] >= 0 AND [AbstentionCount] >= 0 AND ([LatencyMs] IS NULL OR [LatencyMs] >= 0)");
                    table.CheckConstraint("CK_AssistanceRuns_SourceLocale", "[SourceLocale] IN (N'en', N'ml', N'en-ml')");
                    table.CheckConstraint("CK_AssistanceRuns_State", "[State] IN (N'Pending', N'Succeeded', N'Abstained', N'Failed', N'Disabled', N'BudgetExhausted', N'Invalidated')");
                    table.CheckConstraint("CK_AssistanceRuns_TaskType", "[TaskType] IN (N'ClericalWording', N'LiteralCapture')");
                    table.ForeignKey(
                        name: "FK_AssistanceRuns_AssistanceProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "AssistanceProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceRuns_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceRuns_DentistProfiles_ConfirmedByDentistId",
                        column: x => x.ConfirmedByDentistId,
                        principalTable: "DentistProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceRuns_EncounterRevisions_SourceRevisionId",
                        column: x => x.SourceRevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceRuns_Encounters_EncounterId",
                        column: x => x.EncounterId,
                        principalTable: "Encounters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssistanceDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceRevisionNumber = table.Column<int>(type: "int", nullable: false),
                    EncounterVersion = table.Column<int>(type: "int", nullable: false),
                    SourceTextHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TaskType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AllowedFieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SourceRefsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AmbiguitiesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReviewStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ReviewedByDentistId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    TransferAuditRef = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistanceDrafts", x => x.Id);
                    table.CheckConstraint("CK_AssistanceDrafts_ReviewStatus", "[ReviewStatus] IN (N'PendingReview', N'PartiallyTransferred', N'Rejected', N'Invalidated')");
                    table.CheckConstraint("CK_AssistanceDrafts_TaskType", "[TaskType] IN (N'ClericalWording', N'LiteralCapture')");
                    table.ForeignKey(
                        name: "FK_AssistanceDrafts_AssistanceRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "AssistanceRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceDrafts_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceDrafts_DentistProfiles_ReviewedByDentistId",
                        column: x => x.ReviewedByDentistId,
                        principalTable: "DentistProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceDrafts_EncounterRevisions_SourceRevisionId",
                        column: x => x.SourceRevisionId,
                        principalTable: "EncounterRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceDrafts_Encounters_EncounterId",
                        column: x => x.EncounterId,
                        principalTable: "Encounters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssistanceAuditEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorPrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ConfigurationVersion = table.Column<int>(type: "int", nullable: true),
                    LatencyMs = table.Column<int>(type: "int", nullable: true),
                    Disposition = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    OutcomeCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistanceAuditEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssistanceAuditEvents_AspNetUsers_ActorPrincipalId",
                        column: x => x.ActorPrincipalId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceAuditEvents_AssistanceDrafts_DraftId",
                        column: x => x.DraftId,
                        principalTable: "AssistanceDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceAuditEvents_AssistanceProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "AssistanceProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceAuditEvents_AssistanceRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "AssistanceRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceAuditEvents_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistanceAuditEvents_Encounters_EncounterId",
                        column: x => x.EncounterId,
                        principalTable: "Encounters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceAuditEvents_ActorPrincipalId",
                table: "AssistanceAuditEvents",
                column: "ActorPrincipalId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceAuditEvents_ClinicId_Id",
                table: "AssistanceAuditEvents",
                columns: new[] { "ClinicId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceAuditEvents_DraftId",
                table: "AssistanceAuditEvents",
                column: "DraftId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceAuditEvents_EncounterId",
                table: "AssistanceAuditEvents",
                column: "EncounterId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceAuditEvents_ProfileId",
                table: "AssistanceAuditEvents",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceAuditEvents_RunId",
                table: "AssistanceAuditEvents",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceDrafts_ClinicId",
                table: "AssistanceDrafts",
                column: "ClinicId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceDrafts_EncounterId_CreatedAtUtc",
                table: "AssistanceDrafts",
                columns: new[] { "EncounterId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceDrafts_ReviewedByDentistId",
                table: "AssistanceDrafts",
                column: "ReviewedByDentistId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceDrafts_RunId",
                table: "AssistanceDrafts",
                column: "RunId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceDrafts_SourceRevisionId",
                table: "AssistanceDrafts",
                column: "SourceRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceProfiles_ClinicId_Provider",
                table: "AssistanceProfiles",
                columns: new[] { "ClinicId", "Provider" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceRuns_ClinicId",
                table: "AssistanceRuns",
                column: "ClinicId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceRuns_ConfirmedByDentistId",
                table: "AssistanceRuns",
                column: "ConfirmedByDentistId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceRuns_EncounterId_CreatedAtUtc",
                table: "AssistanceRuns",
                columns: new[] { "EncounterId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceRuns_ProfileId_CreatedAtUtc",
                table: "AssistanceRuns",
                columns: new[] { "ProfileId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AssistanceRuns_SourceRevisionId",
                table: "AssistanceRuns",
                column: "SourceRevisionId");

            migrationBuilder.Sql("""
                CREATE TRIGGER [TR_AssistanceAuditEvents_AppendOnly]
                ON [AssistanceAuditEvents]
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    RAISERROR ('Assistance audit events are append-only and immutable.', 16, 1);
                    ROLLBACK TRANSACTION;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [TR_AssistanceAuditEvents_AppendOnly];");
            migrationBuilder.DropTable(
                name: "AssistanceAuditEvents");

            migrationBuilder.DropTable(
                name: "AssistanceDrafts");

            migrationBuilder.DropTable(
                name: "AssistanceRuns");

            migrationBuilder.DropTable(
                name: "AssistanceProfiles");
        }
    }
}
