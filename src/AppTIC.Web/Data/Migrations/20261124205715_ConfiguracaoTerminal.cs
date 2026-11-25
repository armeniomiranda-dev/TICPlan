using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConfiguracaoTerminal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "configuracoes_terminal",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    cais_operacionais = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    velocidade_frente_km_h = table.Column<double>(type: "double precision", nullable: false),
                    velocidade_marcha_atras_km_h = table.Column<double>(type: "double precision", nullable: false),
                    tempo_fixo_marcha_atras_segundos = table.Column<double>(type: "double precision", nullable: false),
                    percurso_marcha_atras_metros = table.Column<double>(type: "double precision", nullable: false),
                    distancia_entrada_canal_metros = table.Column<double>(type: "double precision", nullable: false),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    atualizado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracoes_terminal", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuracoes_terminal");
        }
    }
}
