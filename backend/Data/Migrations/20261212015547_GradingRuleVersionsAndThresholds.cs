using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GradingRuleVersionsAndThresholds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EffectiveFromTermId",
                table: "GradingRules",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OutcomeSuccessThreshold",
                table: "GradingRules",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "PassThreshold",
                table: "GradingRules",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "GradingRules",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "UpdatedById",
                table: "GradingRules",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "GradingRules",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "GradingRuleVersion",
                table: "AssessmentPlans",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OutcomeSuccessThreshold",
                table: "AssessmentPlans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PassThreshold",
                table: "AssessmentPlans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "GradingRuleHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    SnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    EffectiveFromTermId = table.Column<int>(type: "integer", nullable: true),
                    EffectiveFromTermLabel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    AppliedOfferingCount = table.Column<int>(type: "integer", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedById = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradingRuleHistory", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GradingRuleHistory_Version",
                table: "GradingRuleHistory",
                column: "Version");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GradingRuleHistory");

            migrationBuilder.DropColumn(
                name: "EffectiveFromTermId",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "OutcomeSuccessThreshold",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "PassThreshold",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "UpdatedById",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "GradingRules");

            migrationBuilder.DropColumn(
                name: "GradingRuleVersion",
                table: "AssessmentPlans");

            migrationBuilder.DropColumn(
                name: "OutcomeSuccessThreshold",
                table: "AssessmentPlans");

            migrationBuilder.DropColumn(
                name: "PassThreshold",
                table: "AssessmentPlans");
        }
    }
}
