using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TexasApplicatorPortal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddApplicantIssueDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "IssueDate",
                table: "applicator_applicants",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IssueDate",
                table: "applicator_applicants");
        }
    }
}
