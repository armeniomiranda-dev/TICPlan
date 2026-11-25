using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlanosPorOperador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_planos_operacao_ano_em_vigor",
                table: "planos_operacao");

            migrationBuilder.DropIndex(
                name: "ix_planos_operacao_ano_numero",
                table: "planos_operacao");

            migrationBuilder.AddColumn<int>(
                name: "operador_id",
                table: "planos_operacao",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ano_plano",
                table: "importacoes",
                type: "integer",
                nullable: true);

            // Planos já criados (sem operador): o titular (grupo ou operador) das suas circulações ou do feed GTFS da
            // importação; os que não têm nenhum dos dois são removidos (não têm circulações).
            migrationBuilder.Sql("""
                UPDATE planos_operacao p SET operador_id = x.titular
                FROM (SELECT c.plano_operacao_id AS plano, MIN(COALESCE(o.grupo_id, o.id)) AS titular
                      FROM circulacoes c JOIN operadores o ON o.id = c.operador_id
                      WHERE c.plano_operacao_id IS NOT NULL GROUP BY c.plano_operacao_id) x
                WHERE p.id = x.plano;
                UPDATE planos_operacao p SET operador_id = x.titular
                FROM (SELECT i.plano_operacao_id AS plano, MIN(COALESCE(o.grupo_id, o.id)) AS titular
                      FROM importacoes i JOIN gtfs_feeds f ON f.id = i.gtfs_feed_id JOIN operadores o ON o.id = f.operador_id
                      WHERE i.plano_operacao_id IS NOT NULL GROUP BY i.plano_operacao_id) x
                WHERE p.id = x.plano AND p.operador_id = 0;
                UPDATE importacoes i SET plano_operacao_id = NULL WHERE plano_operacao_id IN (SELECT id FROM planos_operacao WHERE operador_id = 0);
                UPDATE planos_operacao SET anterior_id = NULL WHERE anterior_id IN (SELECT id FROM planos_operacao WHERE operador_id = 0);
                DELETE FROM planos_operacao WHERE operador_id = 0;
                UPDATE importacoes i SET ano_plano = p.ano FROM planos_operacao p WHERE p.id = i.plano_operacao_id;
                -- No Excel cada operador vai para o seu plano: a importação fica só com o ano.
                UPDATE importacoes SET plano_operacao_id = NULL WHERE origem = 'Excel';
                """);

            migrationBuilder.CreateIndex(
                name: "ix_planos_operacao_ano_operador_em_vigor",
                table: "planos_operacao",
                columns: new[] { "ano", "operador_id" },
                unique: true,
                filter: "estado = 'EmVigor'");

            migrationBuilder.CreateIndex(
                name: "ix_planos_operacao_ano_operador_id_numero",
                table: "planos_operacao",
                columns: new[] { "ano", "operador_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_planos_operacao_operador_id",
                table: "planos_operacao",
                column: "operador_id");

            migrationBuilder.AddForeignKey(
                name: "fk_planos_operacao_operadores_operador_id",
                table: "planos_operacao",
                column: "operador_id",
                principalTable: "operadores",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_planos_operacao_operadores_operador_id",
                table: "planos_operacao");

            migrationBuilder.DropIndex(
                name: "ix_planos_operacao_ano_operador_em_vigor",
                table: "planos_operacao");

            migrationBuilder.DropIndex(
                name: "ix_planos_operacao_ano_operador_id_numero",
                table: "planos_operacao");

            migrationBuilder.DropIndex(
                name: "ix_planos_operacao_operador_id",
                table: "planos_operacao");

            migrationBuilder.DropColumn(
                name: "operador_id",
                table: "planos_operacao");

            migrationBuilder.DropColumn(
                name: "ano_plano",
                table: "importacoes");

            migrationBuilder.CreateIndex(
                name: "ix_planos_operacao_ano_em_vigor",
                table: "planos_operacao",
                column: "ano",
                unique: true,
                filter: "estado = 'EmVigor'");

            migrationBuilder.CreateIndex(
                name: "ix_planos_operacao_ano_numero",
                table: "planos_operacao",
                columns: new[] { "ano", "numero" },
                unique: true);
        }
    }
}
