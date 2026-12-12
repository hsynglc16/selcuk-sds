using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnswerKeyApprovalAndBookletMapping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AnswerKeyApprovedAt",
                table: "Exams",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AnswerKeyApprovedById",
                table: "Exams",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BookletMappingConfirmedAt",
                table: "Exams",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BookletMappingConfirmedById",
                table: "Exams",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CanonicalQuestionNumber",
                table: "ExamQuestions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OptionMap",
                table: "ExamQuestions",
                type: "text",
                nullable: true);

            // Daha önce tamamlanmış sınavlar o dönemde öğretim elemanınca sonuçlandırılmıştır; onaylı kabul edilir.
            migrationBuilder.Sql(
                "UPDATE \"Exams\" SET \"AnswerKeyApprovedAt\" = NOW(), \"BookletMappingConfirmedAt\" = NOW() WHERE \"IsCompleted\" = TRUE;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnswerKeyApprovedAt",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "AnswerKeyApprovedById",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "BookletMappingConfirmedAt",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "BookletMappingConfirmedById",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "CanonicalQuestionNumber",
                table: "ExamQuestions");

            migrationBuilder.DropColumn(
                name: "OptionMap",
                table: "ExamQuestions");
        }
    }
}
