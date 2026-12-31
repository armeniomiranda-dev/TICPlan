using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlanoPartesLixo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "plano_partes_lixo",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    plano_operacao_id = table.Column<int>(type: "integer", nullable: false),
                    partes = table.Column<int>(type: "integer", nullable: false),
                    horarios = table.Column<int>(type: "integer", nullable: false),
                    percursos = table.Column<int>(type: "integer", nullable: false),
                    dias = table.Column<int>(type: "integer", nullable: false),
                    conteudo = table.Column<byte[]>(type: "bytea", nullable: false),
                    apagado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    apagado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plano_partes_lixo", x => x.id);
                    table.ForeignKey(
                        name: "fk_plano_partes_lixo_planos_operacao_plano_operacao_id",
                        column: x => x.plano_operacao_id,
                        principalTable: "planos_operacao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_plano_partes_lixo_plano_operacao_id",
                table: "plano_partes_lixo",
                column: "plano_operacao_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plano_partes_lixo");
        }
    }
}
