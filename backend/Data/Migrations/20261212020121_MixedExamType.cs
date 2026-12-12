using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MixedExamType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsOpenEnded",
                table: "ExamQuestions",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsOpenEnded",
                table: "ExamQuestions");
        }
    }
}
