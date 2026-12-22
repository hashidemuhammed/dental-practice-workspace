using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPractice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase5ProtectedDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContentDigest",
                table: "ApprovalSnapshots",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContentSnapshotJson",
                table: "ApprovalSnapshots",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HashSchemeVersion",
                table: "ApprovalSnapshots",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccessAudits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClinicId = table.Column<int>(type: "int", nullable: true),
                    DocumentAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ActorRole = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccessAudits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccessAudits_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentAssets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<int>(type: "int", nullable: false),
                    ApprovalSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Digest = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ByteLength = table.Column<long>(type: "bigint", nullable: true),
                    PrivateKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReadyAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentAssets", x => x.Id);
                    table.CheckConstraint("CK_DocumentAssets_ByteLength", "[ByteLength] IS NULL OR [ByteLength] > 0");
                    table.CheckConstraint("CK_DocumentAssets_ReadyDigest", "[Status] <> N'Ready' OR ([Digest] IS NOT NULL AND LEN([Digest]) = 64 AND [ByteLength] > 0 AND [ReadyAtUtc] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_DocumentAssets_ApprovalSnapshots_ApprovalSnapshotId",
                        column: x => x.ApprovalSnapshotId,
                        principalTable: "ApprovalSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentAssets_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentRenderJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LeaseExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentRenderJobs", x => x.Id);
                    table.CheckConstraint("CK_DocumentRenderJobs_AttemptCount", "[AttemptCount] >= 0");
                    table.ForeignKey(
                        name: "FK_DocumentRenderJobs_DocumentAssets_DocumentAssetId",
                        column: x => x.DocumentAssetId,
                        principalTable: "DocumentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalSnapshots_ContentSnapshot",
                table: "ApprovalSnapshots",
                sql: "([HashSchemeVersion] IS NULL AND [ContentSnapshotJson] IS NULL AND [ContentDigest] IS NULL) OR ([HashSchemeVersion] = 1 AND [ContentSnapshotJson] IS NOT NULL AND [ContentDigest] IS NOT NULL AND LEN([ContentDigest]) = 64)");

            migrationBuilder.CreateIndex(
                name: "IX_AccessAudits_ClinicId_Id",
                table: "AccessAudits",
                columns: new[] { "ClinicId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AccessAudits_DocumentAssetId",
                table: "AccessAudits",
                column: "DocumentAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentAssets_ApprovalSnapshotId_TemplateVersion_Locale",
                table: "DocumentAssets",
                columns: new[] { "ApprovalSnapshotId", "TemplateVersion", "Locale" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentAssets_ClinicId_Status_CreatedAtUtc",
                table: "DocumentAssets",
                columns: new[] { "ClinicId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentAssets_PrivateKey",
                table: "DocumentAssets",
                column: "PrivateKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentRenderJobs_DocumentAssetId",
                table: "DocumentRenderJobs",
                column: "DocumentAssetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentRenderJobs_Status_LeaseExpiresAtUtc_CreatedAtUtc",
                table: "DocumentRenderJobs",
                columns: new[] { "Status", "LeaseExpiresAtUtc", "CreatedAtUtc" });

            migrationBuilder.Sql("""
                CREATE TRIGGER [TR_DocumentAssets_Immutable]
                ON [DocumentAssets]
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    IF EXISTS
                    (
                        SELECT 1
                        FROM deleted d
                        LEFT JOIN inserted i ON i.[Id] = d.[Id]
                        WHERE i.[Id] IS NULL
                           OR i.[ClinicId] <> d.[ClinicId]
                           OR i.[ApprovalSnapshotId] <> d.[ApprovalSnapshotId]
                           OR i.[TemplateVersion] <> d.[TemplateVersion]
                           OR i.[Locale] <> d.[Locale]
                           OR i.[PrivateKey] <> d.[PrivateKey]
                           OR i.[CreatedAtUtc] <> d.[CreatedAtUtc]
                    )
                    BEGIN
                        RAISERROR ('Document asset identity and source metadata are immutable.', 16, 1);
                        ROLLBACK TRANSACTION;
                    END
                END
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [TR_DocumentAssets_ClinicScope]
                ON [DocumentAssets]
                AFTER INSERT, UPDATE
                AS
                BEGIN
                    IF EXISTS
                    (
                        SELECT 1
                        FROM inserted a
                        INNER JOIN [ApprovalSnapshots] s ON s.[Id] = a.[ApprovalSnapshotId]
                        INNER JOIN [Encounters] e ON e.[Id] = s.[EncounterId]
                        WHERE a.[ClinicId] <> e.[ClinicId]
                    )
                    BEGIN
                        RAISERROR ('Document asset clinic must match its approved encounter.', 16, 1);
                        ROLLBACK TRANSACTION;
                    END
                END
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [TR_DocumentRenderJobs_AppendOnly]
                ON [DocumentRenderJobs]
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    IF EXISTS
                    (
                        SELECT 1
                        FROM deleted d
                        LEFT JOIN inserted i ON i.[Id] = d.[Id]
                        WHERE i.[Id] IS NULL
                           OR i.[DocumentAssetId] <> d.[DocumentAssetId]
                           OR i.[CreatedAtUtc] <> d.[CreatedAtUtc]
                    )
                    BEGIN
                        RAISERROR ('Document render job identity is immutable and jobs cannot be deleted.', 16, 1);
                        ROLLBACK TRANSACTION;
                    END
                END
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [TR_AccessAudits_AppendOnly]
                ON [AccessAudits]
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    RAISERROR ('Document access audits are append-only and immutable.', 16, 1);
                    ROLLBACK TRANSACTION;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [TR_AccessAudits_AppendOnly];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [TR_DocumentRenderJobs_AppendOnly];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [TR_DocumentAssets_ClinicScope];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [TR_DocumentAssets_Immutable];");
            migrationBuilder.DropTable(
                name: "AccessAudits");

            migrationBuilder.DropTable(
                name: "DocumentRenderJobs");

            migrationBuilder.DropTable(
                name: "DocumentAssets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalSnapshots_ContentSnapshot",
                table: "ApprovalSnapshots");

            migrationBuilder.DropColumn(
                name: "ContentDigest",
                table: "ApprovalSnapshots");

            migrationBuilder.DropColumn(
                name: "ContentSnapshotJson",
                table: "ApprovalSnapshots");

            migrationBuilder.DropColumn(
                name: "HashSchemeVersion",
                table: "ApprovalSnapshots");
        }
    }
}
