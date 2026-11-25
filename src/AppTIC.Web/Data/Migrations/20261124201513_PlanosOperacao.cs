using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlanosOperacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_circulacoes_owner_id_viagem_id",
                table: "circulacoes");

            migrationBuilder.AddColumn<int>(
                name: "plano_operacao_id",
                table: "importacoes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "plano_operacao_id",
                table: "circulacoes",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "planos_operacao",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ano = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado_antes_lixo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    descricao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    anterior_id = table.Column<int>(type: "integer", nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    substituido_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    apagado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    apagado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_planos_operacao", x => x.id);
                    table.ForeignKey(
                        name: "fk_planos_operacao_planos_operacao_anterior_id",
                        column: x => x.anterior_id,
                        principalTable: "planos_operacao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_importacoes_plano_operacao_id",
                table: "importacoes",
                column: "plano_operacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_circulacoes_owner_id_plano_operacao_id_viagem_id",
                table: "circulacoes",
                columns: new[] { "owner_id", "plano_operacao_id", "viagem_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_circulacoes_plano_operacao_id",
                table: "circulacoes",
                column: "plano_operacao_id");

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

            migrationBuilder.CreateIndex(
                name: "ix_planos_operacao_anterior_id",
                table: "planos_operacao",
                column: "anterior_id");

            migrationBuilder.AddForeignKey(
                name: "fk_circulacoes_planos_operacao_plano_operacao_id",
                table: "circulacoes",
                column: "plano_operacao_id",
                principalTable: "planos_operacao",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_importacoes_planos_operacao_plano_operacao_id",
                table: "importacoes",
                column: "plano_operacao_id",
                principalTable: "planos_operacao",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_circulacoes_planos_operacao_plano_operacao_id",
                table: "circulacoes");

            migrationBuilder.DropForeignKey(
                name: "fk_importacoes_planos_operacao_plano_operacao_id",
                table: "importacoes");

            migrationBuilder.DropTable(
                name: "planos_operacao");

            migrationBuilder.DropIndex(
                name: "ix_importacoes_plano_operacao_id",
                table: "importacoes");

            migrationBuilder.DropIndex(
                name: "ix_circulacoes_owner_id_plano_operacao_id_viagem_id",
                table: "circulacoes");

            migrationBuilder.DropIndex(
                name: "ix_circulacoes_plano_operacao_id",
                table: "circulacoes");

            migrationBuilder.DropColumn(
                name: "plano_operacao_id",
                table: "importacoes");

            migrationBuilder.DropColumn(
                name: "plano_operacao_id",
                table: "circulacoes");

            migrationBuilder.CreateIndex(
                name: "ix_circulacoes_owner_id_viagem_id",
                table: "circulacoes",
                columns: new[] { "owner_id", "viagem_id" },
                unique: true);
        }
    }
}
