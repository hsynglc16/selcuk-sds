using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SelcukSDS.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BolognaNewSite : Migration
    {
        /// <summary>Old bologna.selcuk.edu.tr program ids → bolognayeni.selcuk.edu.tr ids (Technology Faculty).</summary>
        private static readonly (string Old, string New)[] ProgramIds =
        [
            ("teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans", "teknoloji_fakultesi-bilgisayar_muhendisligi"),
            ("teknoloji-elektrik_elektronik_muhendisligi-elektrik_elektronik_muhendisligi-lisans", "teknoloji_fakultesi-elektrikelektronik_muhendisligi"),
            ("teknoloji-makine_muhendisligi-makine_muhendisligi-lisans", "teknoloji_fakultesi-makine_muhendisligi"),
            ("teknoloji-mekatronik_muhendisligi-mekatronik_muhendisligi-lisans", "teknoloji_fakultesi-mekatronik_muhendisligi"),
            ("teknoloji-metalurji_ve_malzeme_muhendisligi-metalurji_ve_malzeme_muhendisligi-lisans", "teknoloji_fakultesi-metalurji_ve_malzeme_muhendisligi")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "BolognaCourseId",
                table: "Courses",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "BolognaCourseId",
                table: "BolognaImportItems",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            // bologna.selcuk.edu.tr was replaced by bolognayeni.selcuk.edu.tr: move the known program ids.
            // Open imports were read from the old site (numeric course ids) and cannot fetch details any more.
            foreach (var (oldId, newId) in ProgramIds)
            {
                migrationBuilder.Sql($"UPDATE \"Departments\" SET \"BolognaProgramId\" = '{newId}' WHERE \"BolognaProgramId\" = '{oldId}';");
                migrationBuilder.Sql($"UPDATE \"BolognaImportBatches\" SET \"Status\" = 'Discarded' WHERE \"ProgramId\" = '{oldId}' AND \"Status\" IN ('Fetching', 'Ready');");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (oldId, newId) in ProgramIds)
            {
                migrationBuilder.Sql($"UPDATE \"Departments\" SET \"BolognaProgramId\" = '{oldId}' WHERE \"BolognaProgramId\" = '{newId}';");
            }

            migrationBuilder.AlterColumn<string>(
                name: "BolognaCourseId",
                table: "Courses",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "BolognaCourseId",
                table: "BolognaImportItems",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128,
                oldNullable: true);
        }
    }
}
