using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TexasApplicatorPortal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "applicator_ocr_usage_logs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DraftId = table.Column<long>(type: "bigint", nullable: true),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    EngineUsed = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Success = table.Column<bool>(type: "bit", nullable: false),
                    ErrorSummary = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_ocr_usage_logs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "applicator_users",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false, defaultValue: "Operator"),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "applicator_drafts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReferenceCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TargetType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Stage = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    OperatorUserId = table.Column<long>(type: "bigint", nullable: false),
                    CustomerEmail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CustomerPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    VisaCategory = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    VfsCenter = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PreferredDateFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    PreferredDateTo = table.Column<DateOnly>(type: "date", nullable: true),
                    TravelDate = table.Column<DateOnly>(type: "date", nullable: true),
                    HotelOrHostAddress = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    PauseReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExternalReferenceNo = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_drafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_applicator_drafts_applicator_users_OperatorUserId",
                        column: x => x.OperatorUserId,
                        principalTable: "applicator_users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "applicator_applicants",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DraftId = table.Column<long>(type: "bigint", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Prefix = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    FirstName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    LastName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PassportNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NationalityCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Nationality = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    IssuingCountryCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Gender = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    MrzVerified = table.Column<bool>(type: "bit", nullable: false),
                    OcrConfidence = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    OcrWarningsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsHumanVerified = table.Column<bool>(type: "bit", nullable: false),
                    PassportFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    PassportFilePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_applicants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_applicator_applicants_applicator_drafts_DraftId",
                        column: x => x.DraftId,
                        principalTable: "applicator_drafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "applicator_step_logs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DraftId = table.Column<long>(type: "bigint", nullable: false),
                    ActorUserId = table.Column<long>(type: "bigint", nullable: true),
                    Stage = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Details = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_step_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_applicator_step_logs_applicator_drafts_DraftId",
                        column: x => x.DraftId,
                        principalTable: "applicator_drafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_applicants_DraftId_SortOrder",
                table: "applicator_applicants",
                columns: new[] { "DraftId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_drafts_OperatorUserId_UpdatedAtUtc",
                table: "applicator_drafts",
                columns: new[] { "OperatorUserId", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_drafts_ReferenceCode",
                table: "applicator_drafts",
                column: "ReferenceCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_applicator_ocr_usage_logs_CreatedAtUtc",
                table: "applicator_ocr_usage_logs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_applicator_step_logs_DraftId_CreatedAtUtc",
                table: "applicator_step_logs",
                columns: new[] { "DraftId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_users_Email",
                table: "applicator_users",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "applicator_applicants");

            migrationBuilder.DropTable(
                name: "applicator_ocr_usage_logs");

            migrationBuilder.DropTable(
                name: "applicator_step_logs");

            migrationBuilder.DropTable(
                name: "applicator_drafts");

            migrationBuilder.DropTable(
                name: "applicator_users");
        }
    }
}
