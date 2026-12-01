using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class OperacaoViaturas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "estadias_terminal",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    matricula = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    operador_frota = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    matricula_autorizada = table.Column<bool>(type: "boolean", nullable: true),
                    entrada_minutos = table.Column<int>(type: "integer", nullable: false),
                    saida_minutos = table.Column<int>(type: "integer", nullable: true),
                    saida_prevista_minutos = table.Column<int>(type: "integer", nullable: false),
                    cais_planeado = table.Column<int>(type: "integer", nullable: true),
                    cais = table.Column<int>(type: "integer", nullable: true),
                    cais_reatribuido = table.Column<bool>(type: "boolean", nullable: false),
                    categoria_tarifa = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    tarifa = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    observacoes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    registado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    registado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estadias_terminal", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "plano_viaturas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    circulacao_id = table.Column<int>(type: "integer", nullable: false),
                    matricula = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plano_viaturas", x => x.id);
                    table.ForeignKey(
                        name: "fk_plano_viaturas_circulacoes_circulacao_id",
                        column: x => x.circulacao_id,
                        principalTable: "circulacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "viaturas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    matricula = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    operador_nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    autorizada = table.Column<bool>(type: "boolean", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_viaturas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "estadia_servicos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    estadia_id = table.Column<int>(type: "integer", nullable: false),
                    circulacao_id = table.Column<int>(type: "integer", nullable: true),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    ordem = table.Column<int>(type: "integer", nullable: false),
                    modo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    matricula_planeada = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    matricula_real = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    hora_prevista_minutos = table.Column<int>(type: "integer", nullable: true),
                    atraso_minutos = table.Column<int>(type: "integer", nullable: true),
                    atraso_partida_minutos = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estadia_servicos", x => x.id);
                    table.ForeignKey(
                        name: "fk_estadia_servicos_circulacoes_circulacao_id",
                        column: x => x.circulacao_id,
                        principalTable: "circulacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_estadia_servicos_estadias_terminal_estadia_id",
                        column: x => x.estadia_id,
                        principalTable: "estadias_terminal",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_estadia_servicos_circulacao_id",
                table: "estadia_servicos",
                column: "circulacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_estadia_servicos_data_circulacao_id",
                table: "estadia_servicos",
                columns: new[] { "data", "circulacao_id" });

            migrationBuilder.CreateIndex(
                name: "ix_estadia_servicos_estadia_id",
                table: "estadia_servicos",
                column: "estadia_id");

            migrationBuilder.CreateIndex(
                name: "ix_estadias_terminal_data_matricula",
                table: "estadias_terminal",
                columns: new[] { "data", "matricula" });

            migrationBuilder.CreateIndex(
                name: "ix_plano_viaturas_circulacao_id",
                table: "plano_viaturas",
                column: "circulacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_plano_viaturas_data_circulacao_id_matricula",
                table: "plano_viaturas",
                columns: new[] { "data", "circulacao_id", "matricula" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_plano_viaturas_data_matricula",
                table: "plano_viaturas",
                columns: new[] { "data", "matricula" });

            migrationBuilder.CreateIndex(
                name: "ix_viaturas_matricula_operador_nome",
                table: "viaturas",
                columns: new[] { "matricula", "operador_nome" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "estadia_servicos");

            migrationBuilder.DropTable(
                name: "plano_viaturas");

            migrationBuilder.DropTable(
                name: "viaturas");

            migrationBuilder.DropTable(
                name: "estadias_terminal");
        }
    }
}
