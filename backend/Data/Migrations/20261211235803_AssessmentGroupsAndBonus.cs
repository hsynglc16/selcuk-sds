using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AssessmentGroupsAndBonus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BonusMaxPoints",
                table: "AssessmentPlans",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 5m);

            migrationBuilder.AddColumn<int>(
                name: "GroupWeight",
                table: "AssessmentComponents",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ParentComponentId",
                table: "AssessmentComponents",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentComponents_ParentComponentId",
                table: "AssessmentComponents",
                column: "ParentComponentId");

            migrationBuilder.AddForeignKey(
                name: "FK_AssessmentComponents_AssessmentComponents_ParentComponentId",
                table: "AssessmentComponents",
                column: "ParentComponentId",
                principalTable: "AssessmentComponents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssessmentComponents_AssessmentComponents_ParentComponentId",
                table: "AssessmentComponents");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentComponents_ParentComponentId",
                table: "AssessmentComponents");

            migrationBuilder.DropColumn(
                name: "BonusMaxPoints",
                table: "AssessmentPlans");

            migrationBuilder.DropColumn(
                name: "GroupWeight",
                table: "AssessmentComponents");

            migrationBuilder.DropColumn(
                name: "ParentComponentId",
                table: "AssessmentComponents");
        }
    }
}
