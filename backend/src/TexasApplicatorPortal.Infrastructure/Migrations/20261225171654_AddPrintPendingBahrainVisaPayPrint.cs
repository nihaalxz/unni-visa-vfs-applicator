using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TexasApplicatorPortal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPrintPendingBahrainVisaPayPrint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "SourceSalesApplicantId",
                table: "applicator_drafts",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SourceSalesVisaId",
                table: "applicator_drafts",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_applicator_drafts_TargetType_SourceSalesVisaId_SourceSalesApplicantId",
                table: "applicator_drafts",
                columns: new[] { "TargetType", "SourceSalesVisaId", "SourceSalesApplicantId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_applicator_drafts_TargetType_SourceSalesVisaId_SourceSalesApplicantId",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "SourceSalesApplicantId",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "SourceSalesVisaId",
                table: "applicator_drafts");
        }
    }
}
