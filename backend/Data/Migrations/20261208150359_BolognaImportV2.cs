using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BolognaImportV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hand-edited: the operations are reordered so existing outcomes, their
            // question mappings and the offerings' outcome links survive the move to
            // versioned outcome sets. EF scaffolded a rename CourseId -> OrderNo; it is
            // replaced by a separate OrderNo column so CourseId can drive the backfill.

            // Phase 1: new tables.
            migrationBuilder.CreateTable(
                name: "BolognaImportBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DepartmentId = table.Column<int>(type: "integer", nullable: false),
                    ProgramId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StartedById = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AppliedById = table.Column<int>(type: "integer", nullable: true),
                    AppliedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConcurrencyStamp = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BolognaImportBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BolognaImportBatches_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BolognaImportBatches_Users_AppliedById",
                        column: x => x.AppliedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_BolognaImportBatches_Users_StartedById",
                        column: x => x.StartedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExamOutcomeMappings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ExamId = table.Column<int>(type: "integer", nullable: false),
                    LearningOutcomeId = table.Column<int>(type: "integer", nullable: false),
                    MappedQuestionNumbersJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamOutcomeMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamOutcomeMappings_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExamOutcomeMappings_LearningOutcomes_LearningOutcomeId",
                        column: x => x.LearningOutcomeId,
                        principalTable: "LearningOutcomes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BolognaImportItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BatchId = table.Column<int>(type: "integer", nullable: false),
                    CourseCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CourseName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Semester = table.Column<int>(type: "integer", nullable: true),
                    Ects = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    CourseType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TheoryHours = table.Column<int>(type: "integer", nullable: true),
                    PracticeHours = table.Column<int>(type: "integer", nullable: true),
                    BolognaCourseId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    OutcomesJson = table.Column<string>(type: "jsonb", nullable: false),
                    MatchedCourseId = table.Column<int>(type: "integer", nullable: true),
                    ChangeKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OutcomesChanged = table.Column<bool>(type: "boolean", nullable: false),
                    DetailStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Warning = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsBlocked = table.Column<bool>(type: "boolean", nullable: false),
                    Decision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BolognaImportItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BolognaImportItems_BolognaImportBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "BolognaImportBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BolognaImportItems_Courses_MatchedCourseId",
                        column: x => x.MatchedCourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "LearningOutcomeSets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CourseId = table.Column<int>(type: "integer", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ImportBatchId = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningOutcomeSets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LearningOutcomeSets_BolognaImportBatches_ImportBatchId",
                        column: x => x.ImportBatchId,
                        principalTable: "BolognaImportBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_LearningOutcomeSets_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LearningOutcomeSets_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            // Phase 2: new columns on existing tables.
            migrationBuilder.AddColumn<string>(
                name: "BolognaProgramId",
                table: "Departments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BolognaSyncedAt",
                table: "Departments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BolognaCourseId",
                table: "Courses",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CourseType",
                table: "Courses",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActiveInCatalog",
                table: "Courses",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "PracticeHours",
                table: "Courses",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TheoryHours",
                table: "Courses",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LearningOutcomeSetId",
                table: "CourseOfferings",
                type: "integer",
                nullable: true);

            // Phase 3: new LearningOutcomes columns (set id nullable until backfilled).
            migrationBuilder.AddColumn<int>(
                name: "LearningOutcomeSetId",
                table: "LearningOutcomes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "LearningOutcomes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "OrderNo",
                table: "LearningOutcomes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Phase 4: data migration. Every course with outcomes gets a v1 Manual set,
            // outcomes are numbered DÖÇ1..n, the old per-course question mappings are
            // copied to every exam of the course's offerings, and offerings are pinned.
            migrationBuilder.Sql("""
                INSERT INTO "LearningOutcomeSets" ("CourseId", "VersionNo", "Source", "Note", "CreatedAt")
                SELECT DISTINCT "CourseId", 1, 'Manual', 'Geçiş öncesi veri', now()
                FROM "LearningOutcomes";

                UPDATE "LearningOutcomes" lo
                SET "LearningOutcomeSetId" = s."Id"
                FROM "LearningOutcomeSets" s
                WHERE s."CourseId" = lo."CourseId";

                UPDATE "LearningOutcomes" lo
                SET "OrderNo" = r.rn, "Code" = 'DÖÇ' || r.rn
                FROM (SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "CourseId" ORDER BY "Id") AS rn FROM "LearningOutcomes") r
                WHERE r."Id" = lo."Id";

                INSERT INTO "ExamOutcomeMappings" ("ExamId", "LearningOutcomeId", "MappedQuestionNumbersJson")
                SELECT e."Id", lo."Id", lo."MappedQuestionNumbersJson"
                FROM "LearningOutcomes" lo
                JOIN "CourseOfferings" o ON o."CourseId" = lo."CourseId"
                JOIN "Exams" e ON e."OfferingId" = o."Id";

                UPDATE "CourseOfferings" o
                SET "LearningOutcomeSetId" = s."Id"
                FROM "LearningOutcomeSets" s
                WHERE s."CourseId" = o."CourseId";
                """);

            // Phase 5: tighten, drop the old columns, then create indexes and FKs.
            migrationBuilder.AlterColumn<int>(
                name: "LearningOutcomeSetId",
                table: "LearningOutcomes",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_LearningOutcomes_Courses_CourseId",
                table: "LearningOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_LearningOutcomes_CourseId",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "CourseId",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "MappedQuestionNumbersJson",
                table: "LearningOutcomes");

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_LearningOutcomeSetId_OrderNo",
                table: "LearningOutcomes",
                columns: new[] { "LearningOutcomeSetId", "OrderNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourseOfferings_LearningOutcomeSetId",
                table: "CourseOfferings",
                column: "LearningOutcomeSetId");

            migrationBuilder.CreateIndex(
                name: "IX_BolognaImportBatches_AppliedById",
                table: "BolognaImportBatches",
                column: "AppliedById");

            migrationBuilder.CreateIndex(
                name: "IX_BolognaImportBatches_StartedById",
                table: "BolognaImportBatches",
                column: "StartedById");

            migrationBuilder.CreateIndex(
                name: "UX_BolognaImportBatches_OpenPerDepartment",
                table: "BolognaImportBatches",
                column: "DepartmentId",
                unique: true,
                filter: "\"Status\" IN ('Fetching', 'Ready')");

            migrationBuilder.CreateIndex(
                name: "IX_BolognaImportItems_BatchId",
                table: "BolognaImportItems",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_BolognaImportItems_MatchedCourseId",
                table: "BolognaImportItems",
                column: "MatchedCourseId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamOutcomeMappings_ExamId_LearningOutcomeId",
                table: "ExamOutcomeMappings",
                columns: new[] { "ExamId", "LearningOutcomeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExamOutcomeMappings_LearningOutcomeId",
                table: "ExamOutcomeMappings",
                column: "LearningOutcomeId");

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomeSets_CourseId_VersionNo",
                table: "LearningOutcomeSets",
                columns: new[] { "CourseId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomeSets_CreatedById",
                table: "LearningOutcomeSets",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomeSets_ImportBatchId",
                table: "LearningOutcomeSets",
                column: "ImportBatchId");

            migrationBuilder.AddForeignKey(
                name: "FK_CourseOfferings_LearningOutcomeSets_LearningOutcomeSetId",
                table: "CourseOfferings",
                column: "LearningOutcomeSetId",
                principalTable: "LearningOutcomeSets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningOutcomes_LearningOutcomeSets_LearningOutcomeSetId",
                table: "LearningOutcomes",
                column: "LearningOutcomeSetId",
                principalTable: "LearningOutcomeSets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Lossy dev rollback. Hand-edited: the scaffolded Down renamed OrderNo back to
            // CourseId (wrong values) and used '' as a jsonb default (invalid JSON). Instead,
            // CourseId is restored from the outcome's set and mappings reset to '[]'.
            // Outcomes of every set version are kept; per-exam mappings are discarded.
            migrationBuilder.AddColumn<int>(
                name: "CourseId",
                table: "LearningOutcomes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MappedQuestionNumbersJson",
                table: "LearningOutcomes",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.Sql("""
                UPDATE "LearningOutcomes" lo
                SET "CourseId" = s."CourseId"
                FROM "LearningOutcomeSets" s
                WHERE s."Id" = lo."LearningOutcomeSetId";
                """);

            migrationBuilder.AlterColumn<int>(
                name: "CourseId",
                table: "LearningOutcomes",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_CourseOfferings_LearningOutcomeSets_LearningOutcomeSetId",
                table: "CourseOfferings");

            migrationBuilder.DropForeignKey(
                name: "FK_LearningOutcomes_LearningOutcomeSets_LearningOutcomeSetId",
                table: "LearningOutcomes");

            migrationBuilder.DropTable(
                name: "BolognaImportItems");

            migrationBuilder.DropTable(
                name: "ExamOutcomeMappings");

            migrationBuilder.DropTable(
                name: "LearningOutcomeSets");

            migrationBuilder.DropTable(
                name: "BolognaImportBatches");

            migrationBuilder.DropIndex(
                name: "IX_LearningOutcomes_LearningOutcomeSetId_OrderNo",
                table: "LearningOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_CourseOfferings_LearningOutcomeSetId",
                table: "CourseOfferings");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "OrderNo",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "LearningOutcomeSetId",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "BolognaProgramId",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "BolognaSyncedAt",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "BolognaCourseId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "CourseType",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "IsActiveInCatalog",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "PracticeHours",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "TheoryHours",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "LearningOutcomeSetId",
                table: "CourseOfferings");

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_CourseId",
                table: "LearningOutcomes",
                column: "CourseId");

            migrationBuilder.AddForeignKey(
                name: "FK_LearningOutcomes_Courses_CourseId",
                table: "LearningOutcomes",
                column: "CourseId",
                principalTable: "Courses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
