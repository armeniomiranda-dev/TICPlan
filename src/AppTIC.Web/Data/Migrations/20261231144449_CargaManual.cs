using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CargaManual : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "carga_manual",
                table: "operadores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "operador_id",
                table: "calendarios",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_calendarios_operador_id",
                table: "calendarios",
                column: "operador_id");

            migrationBuilder.AddForeignKey(
                name: "fk_calendarios_operadores_operador_id",
                table: "calendarios",
                column: "operador_id",
                principalTable: "operadores",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // Calendários existentes: o operador das circulações, ou o grupo se forem de vários operadores do mesmo grupo.
            migrationBuilder.Sql("""
                UPDATE calendarios c SET operador_id = COALESCE(x.operador, x.titular)
                  FROM (SELECT l.calendario_id,
                               CASE WHEN min(o.id) = max(o.id) THEN min(o.id) END AS operador,
                               CASE WHEN min(COALESCE(o.grupo_id, o.id)) = max(COALESCE(o.grupo_id, o.id)) THEN min(COALESCE(o.grupo_id, o.id)) END AS titular
                          FROM calendario_horarios l
                          JOIN horarios h ON h.id = l.horario_id
                          JOIN circulacoes k ON k.id = h.circulacao_id
                          JOIN operadores o ON o.id = k.operador_id
                         GROUP BY l.calendario_id) x
                 WHERE x.calendario_id = c.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_calendarios_operadores_operador_id",
                table: "calendarios");

            migrationBuilder.DropIndex(
                name: "ix_calendarios_operador_id",
                table: "calendarios");

            migrationBuilder.DropColumn(
                name: "carga_manual",
                table: "operadores");

            migrationBuilder.DropColumn(
                name: "operador_id",
                table: "calendarios");
        }
    }
}
