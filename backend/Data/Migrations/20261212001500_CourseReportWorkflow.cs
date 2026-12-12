using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CourseReportWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CourseReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OfferingId = table.Column<int>(type: "integer", nullable: false),
                    ExamId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    GeneralEvaluation = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                    AiDraftEvaluation = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                    AiModel = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    AiGeneratedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EvaluationUpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EvaluationUpdatedById = table.Column<int>(type: "integer", nullable: true),
                    HighSampleCount = table.Column<int>(type: "integer", nullable: false),
                    MiddleSampleCount = table.Column<int>(type: "integer", nullable: false),
                    LowSampleCount = table.Column<int>(type: "integer", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedById = table.Column<int>(type: "integer", nullable: true),
                    SubmissionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewedById = table.Column<int>(type: "integer", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CourseReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CourseReports_CourseOfferings_OfferingId",
                        column: x => x.OfferingId,
                        principalTable: "CourseOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CourseReports_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CourseReports_ExamId",
                table: "CourseReports",
                column: "ExamId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseReports_OfferingId_ExamId",
                table: "CourseReports",
                columns: new[] { "OfferingId", "ExamId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CourseReports");
        }
    }
}
