using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OneTimeLoginCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EmailIsPlaceholder",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Accounts opened from Bologna before this flag existed cannot be told apart: their address may have been made up.
            // Treat them as unverified until the staff-directory sync (or the head) confirms the address.
            migrationBuilder.Sql("UPDATE \"Users\" SET \"EmailIsPlaceholder\" = TRUE WHERE \"PersonnelId\" LIKE 'BLG%';");

            migrationBuilder.AddColumn<bool>(
                name: "TempPasswordSingleUse",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "TempPasswordUsedAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailIsPlaceholder",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TempPasswordSingleUse",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TempPasswordUsedAt",
                table: "Users");
        }
    }
}
