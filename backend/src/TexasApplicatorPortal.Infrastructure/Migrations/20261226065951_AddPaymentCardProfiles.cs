using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TexasApplicatorPortal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentCardProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "applicator_payment_cards",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CardholderName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    EncryptedCardNumber = table.Column<byte[]>(type: "varbinary(512)", maxLength: 512, nullable: false),
                    CardNonce = table.Column<byte[]>(type: "varbinary(24)", maxLength: 24, nullable: false),
                    CardTag = table.Column<byte[]>(type: "varbinary(24)", maxLength: 24, nullable: false),
                    Last4 = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    CardBrand = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ExpiryMonth = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                    ExpiryYear = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicator_payment_cards", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_applicator_payment_cards_IsActive_IsDefault",
                table: "applicator_payment_cards",
                columns: new[] { "IsActive", "IsDefault" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "applicator_payment_cards");
        }
    }
}
