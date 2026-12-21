using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPractice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase4EncounterAuthorForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_PrescriptionDrafts_AuthorDentistId",
                table: "PrescriptionDrafts",
                column: "AuthorDentistId");

            migrationBuilder.CreateIndex(
                name: "IX_EncounterRevisions_AuthorDentistId",
                table: "EncounterRevisions",
                column: "AuthorDentistId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalSnapshots_AuthorizedDentistId",
                table: "ApprovalSnapshots",
                column: "AuthorizedDentistId");

            migrationBuilder.CreateIndex(
                name: "IX_AmendmentLinks_CreatedByDentistId",
                table: "AmendmentLinks",
                column: "CreatedByDentistId");

            migrationBuilder.AddForeignKey(
                name: "FK_AmendmentLinks_DentistProfiles_CreatedByDentistId",
                table: "AmendmentLinks",
                column: "CreatedByDentistId",
                principalTable: "DentistProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ApprovalSnapshots_DentistProfiles_AuthorizedDentistId",
                table: "ApprovalSnapshots",
                column: "AuthorizedDentistId",
                principalTable: "DentistProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EncounterRevisions_DentistProfiles_AuthorDentistId",
                table: "EncounterRevisions",
                column: "AuthorDentistId",
                principalTable: "DentistProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PrescriptionDrafts_DentistProfiles_AuthorDentistId",
                table: "PrescriptionDrafts",
                column: "AuthorDentistId",
                principalTable: "DentistProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AmendmentLinks_DentistProfiles_CreatedByDentistId",
                table: "AmendmentLinks");

            migrationBuilder.DropForeignKey(
                name: "FK_ApprovalSnapshots_DentistProfiles_AuthorizedDentistId",
                table: "ApprovalSnapshots");

            migrationBuilder.DropForeignKey(
                name: "FK_EncounterRevisions_DentistProfiles_AuthorDentistId",
                table: "EncounterRevisions");

            migrationBuilder.DropForeignKey(
                name: "FK_PrescriptionDrafts_DentistProfiles_AuthorDentistId",
                table: "PrescriptionDrafts");

            migrationBuilder.DropIndex(
                name: "IX_PrescriptionDrafts_AuthorDentistId",
                table: "PrescriptionDrafts");

            migrationBuilder.DropIndex(
                name: "IX_EncounterRevisions_AuthorDentistId",
                table: "EncounterRevisions");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalSnapshots_AuthorizedDentistId",
                table: "ApprovalSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_AmendmentLinks_CreatedByDentistId",
                table: "AmendmentLinks");
        }
    }
}
