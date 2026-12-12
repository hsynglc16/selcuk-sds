using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogOffering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OfferingId",
                table: "AuditLogs",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OfferingId",
                table: "AuditLogs");
        }
    }
}
