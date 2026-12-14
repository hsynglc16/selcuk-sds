using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <summary>
    /// Selçuk has no personnel number: the column goes away. Accounts opened from Bologna were recognised by their
    /// generated "BLG..." number; that becomes the explicit <c>CreatedFromBologna</c> flag before the column is dropped.
    /// </summary>
    public partial class RemovePersonnelId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CreatedFromBologna",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE \"Users\" SET \"CreatedFromBologna\" = TRUE WHERE \"PersonnelId\" LIKE 'BLG%';");

            migrationBuilder.DropIndex(
                name: "IX_Users_PersonnelId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PersonnelId",
                table: "Users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PersonnelId",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // The original numbers are gone; the user id keeps the restored column unique.
            migrationBuilder.Sql(
                "UPDATE \"Users\" SET \"PersonnelId\" = CASE WHEN \"CreatedFromBologna\" THEN 'BLG' ELSE 'U' END || \"Id\"::text;");

            migrationBuilder.CreateIndex(
                name: "IX_Users_PersonnelId",
                table: "Users",
                column: "PersonnelId",
                unique: true);

            migrationBuilder.DropColumn(
                name: "CreatedFromBologna",
                table: "Users");
        }
    }
}
