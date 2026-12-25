using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TexasApplicatorPortal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase2PresetsExtensionAndApplicantFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApplicationCountryCode",
                table: "applicator_drafts",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApplicationFor",
                table: "applicator_drafts",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AppliedPresetId",
                table: "applicator_drafts",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AppliedPresetName",
                table: "applicator_drafts",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EntryCount",
                table: "applicator_drafts",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvitationNumber",
                table: "applicator_drafts",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PortOfEntry",
                table: "applicator_drafts",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PurposeOfVisit",
                table: "applicator_drafts",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SaudiMission",
                table: "applicator_drafts",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SponsorIdentificationNumber",
                table: "applicator_drafts",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransportMode",
                table: "applicator_drafts",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisaType",
                table: "applicator_drafts",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisaValidity",
                table: "applicator_drafts",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AddressLine1",
                table: "applicator_applicants",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AddressLine2",
                table: "applicator_applicants",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "District",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "applicator_applicants",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FieldProvenanceJson",
                table: "applicator_applicants",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasArabicPassport",
                table: "applicator_applicants",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaritalStatus",
                table: "applicator_applicants",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Occupation",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OtherName",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PassportType",
                table: "applicator_applicants",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhoneCountryCode",
                table: "applicator_applicants",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhoneNumber",
                table: "applicator_applicants",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlaceOfBirth",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlaceOfIssue",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PortOfEntry",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PostalCode",
                table: "applicator_applicants",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PurposeOfVisit",
                table: "applicator_applicants",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Qualification",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Religion",
                table: "applicator_applicants",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecondName",
                table: "applicator_applicants",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceOfDegree",
                table: "applicator_applicants",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransportMode",
                table: "applicator_applicants",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "applicator_extension_pairings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PairingCodeHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DraftId = table.Column<long>(type: "bigint", nullable: false),
                    OperatorUserId = table.Column<long>(type: "bigint", nullable: false),
                    ExtensionId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExchangedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_extension_pairings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_applicator_extension_pairings_applicator_drafts_DraftId",
                        column: x => x.DraftId,
                        principalTable: "applicator_drafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_applicator_extension_pairings_applicator_users_OperatorUserId",
                        column: x => x.OperatorUserId,
                        principalTable: "applicator_users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "applicator_extension_sessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SessionTokenHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DraftId = table.Column<long>(type: "bigint", nullable: false),
                    OperatorUserId = table.Column<long>(type: "bigint", nullable: false),
                    PairingId = table.Column<long>(type: "bigint", nullable: true),
                    ExtensionId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    DeviceLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    IsRevoked = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastUsedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_extension_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_applicator_extension_sessions_applicator_drafts_DraftId",
                        column: x => x.DraftId,
                        principalTable: "applicator_drafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_applicator_extension_sessions_applicator_users_OperatorUserId",
                        column: x => x.OperatorUserId,
                        principalTable: "applicator_users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "applicator_presets",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TargetType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ApplicationCountryCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    VisaType = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    EntryCount = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    VisaValidity = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    ApplicationFor = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    VfsCenter = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    SaudiMission = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    PortOfEntry = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PurposeOfVisit = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TransportMode = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_presets", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_extension_pairings_DraftId_OperatorUserId_Status",
                table: "applicator_extension_pairings",
                columns: new[] { "DraftId", "OperatorUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_extension_pairings_OperatorUserId",
                table: "applicator_extension_pairings",
                column: "OperatorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_applicator_extension_pairings_PairingCodeHash",
                table: "applicator_extension_pairings",
                column: "PairingCodeHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_applicator_extension_sessions_DraftId_OperatorUserId_IsRevoked",
                table: "applicator_extension_sessions",
                columns: new[] { "DraftId", "OperatorUserId", "IsRevoked" });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_extension_sessions_OperatorUserId",
                table: "applicator_extension_sessions",
                column: "OperatorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_applicator_extension_sessions_SessionTokenHash",
                table: "applicator_extension_sessions",
                column: "SessionTokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_applicator_presets_TargetType_IsActive_IsDefault",
                table: "applicator_presets",
                columns: new[] { "TargetType", "IsActive", "IsDefault" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "applicator_extension_pairings");

            migrationBuilder.DropTable(
                name: "applicator_extension_sessions");

            migrationBuilder.DropTable(
                name: "applicator_presets");

            migrationBuilder.DropColumn(
                name: "ApplicationCountryCode",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "ApplicationFor",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "AppliedPresetId",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "AppliedPresetName",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "EntryCount",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "InvitationNumber",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "PortOfEntry",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "PurposeOfVisit",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "SaudiMission",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "SponsorIdentificationNumber",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "TransportMode",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "VisaType",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "VisaValidity",
                table: "applicator_drafts");

            migrationBuilder.DropColumn(
                name: "AddressLine1",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "AddressLine2",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "City",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "District",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "FieldProvenanceJson",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "HasArabicPassport",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "MaritalStatus",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "Occupation",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "OtherName",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PassportType",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PhoneCountryCode",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PhoneNumber",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PlaceOfBirth",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PlaceOfIssue",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PortOfEntry",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PostalCode",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "PurposeOfVisit",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "Qualification",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "Religion",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "SecondName",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "SourceOfDegree",
                table: "applicator_applicants");

            migrationBuilder.DropColumn(
                name: "TransportMode",
                table: "applicator_applicants");
        }
    }
}
