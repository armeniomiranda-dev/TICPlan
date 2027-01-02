using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ImportacaoRelatorios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "importacao_relatorios",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    importacao_id = table.Column<int>(type: "integer", nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    utilizador = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    modo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    partes = table.Column<int>(type: "integer", nullable: false),
                    nome_ficheiro = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    planos_antes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    planos_depois = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    novas = table.Column<int>(type: "integer", nullable: false),
                    removidas = table.Column<int>(type: "integer", nullable: false),
                    alteradas = table.Column<int>(type: "integer", nullable: false),
                    iguais = table.Column<int>(type: "integer", nullable: false),
                    conflitos = table.Column<int>(type: "integer", nullable: false),
                    conteudo = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importacao_relatorios", x => x.id);
                    table.ForeignKey(
                        name: "fk_importacao_relatorios_importacoes_importacao_id",
                        column: x => x.importacao_id,
                        principalTable: "importacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_importacao_relatorios_importacao_id",
                table: "importacao_relatorios",
                column: "importacao_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "importacao_relatorios");
        }
    }
}
