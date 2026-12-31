using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TripIdFeriadosCalendarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "trip_ids",
                table: "circulacoes",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "trip_id",
                table: "circulacao_horarios_tic",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // Nas circulações importadas do GTFS, o ID de viagem é o trip_id.
            migrationBuilder.Sql("""
                UPDATE circulacoes SET trip_ids = ARRAY[viagem_id]::text[] WHERE gtfs_feed_id IS NOT NULL;
                UPDATE circulacao_horarios_tic h SET trip_id = c.viagem_id
                  FROM circulacoes c WHERE c.id = h.circulacao_id AND c.gtfs_feed_id IS NOT NULL;
                """);

            migrationBuilder.CreateTable(
                name: "calendarios",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    data_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    data_fim = table.Column<DateOnly>(type: "date", nullable: false),
                    dias_semana = table.Column<List<int>>(type: "integer[]", nullable: false),
                    recorrencia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    intervalo = table.Column<int>(type: "integer", nullable: true),
                    data_referencia = table.Column<DateOnly>(type: "date", nullable: true),
                    ocorrencias = table.Column<List<int>>(type: "integer[]", nullable: false),
                    owner_id = table.Column<string>(type: "text", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendarios", x => x.id);
                    table.CheckConstraint("ck_calendarios_periodo", "data_fim >= data_inicio");
                    table.ForeignKey(
                        name: "fk_calendarios_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "feriado_tipos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    municipio = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    dico = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feriado_tipos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "calendario_circulacoes",
                columns: table => new
                {
                    calendario_id = table.Column<int>(type: "integer", nullable: false),
                    circulacao_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendario_circulacoes", x => new { x.calendario_id, x.circulacao_id });
                    table.ForeignKey(
                        name: "fk_calendario_circulacoes_calendarios_calendario_id",
                        column: x => x.calendario_id,
                        principalTable: "calendarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_calendario_circulacoes_circulacoes_circulacao_id",
                        column: x => x.circulacao_id,
                        principalTable: "circulacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendario_excecoes",
                columns: table => new
                {
                    calendario_id = table.Column<int>(type: "integer", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    circula = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendario_excecoes", x => new { x.calendario_id, x.data });
                    table.ForeignKey(
                        name: "fk_calendario_excecoes_calendarios_calendario_id",
                        column: x => x.calendario_id,
                        principalTable: "calendarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendario_feriados",
                columns: table => new
                {
                    calendario_id = table.Column<int>(type: "integer", nullable: false),
                    feriado_tipo_id = table.Column<int>(type: "integer", nullable: false),
                    circula = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendario_feriados", x => new { x.calendario_id, x.feriado_tipo_id });
                    table.ForeignKey(
                        name: "fk_calendario_feriados_calendarios_calendario_id",
                        column: x => x.calendario_id,
                        principalTable: "calendarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_calendario_feriados_feriado_tipos_feriado_tipo_id",
                        column: x => x.feriado_tipo_id,
                        principalTable: "feriado_tipos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "feriados",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    feriado_tipo_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feriados", x => x.id);
                    table.ForeignKey(
                        name: "fk_feriados_feriado_tipos_feriado_tipo_id",
                        column: x => x.feriado_tipo_id,
                        principalTable: "feriado_tipos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "feriado_tipos",
                columns: new[] { "id", "descricao", "dico", "municipio", "tipo" },
                values: new object[,]
                {
                    { 1, "Ano Novo", null, null, "Nacional" },
                    { 2, "Carnaval", null, null, "Opcional" },
                    { 3, "Sexta-Feira Santa", null, null, "Nacional" },
                    { 4, "Páscoa", null, null, "Religioso" },
                    { 5, "Dia da Liberdade", null, null, "Nacional" },
                    { 6, "Dia do Trabalhador", null, null, "Nacional" },
                    { 7, "Corpo de Deus", null, null, "Nacional" },
                    { 8, "Dia de Portugal, de Camões e das Comunidades Portuguesas", null, null, "Nacional" },
                    { 9, "Assunção de Nossa Senhora", null, null, "Nacional" },
                    { 10, "Implantação da República", null, null, "Nacional" },
                    { 11, "Dia de Todos os Santos", null, null, "Nacional" },
                    { 12, "Restauração da Independência", null, null, "Nacional" },
                    { 13, "Imaculada Conceição", null, null, "Nacional" },
                    { 14, "Natal", null, null, "Nacional" },
                    { 101, "Feriado Municipal", "0104", "Arouca", "Municipal" },
                    { 102, "Feriado Municipal", "0107", "Espinho", "Municipal" },
                    { 103, "Feriado Municipal", "1304", "Gondomar", "Municipal" },
                    { 104, "Feriado Municipal", "1306", "Maia", "Municipal" },
                    { 105, "Feriado Municipal", "1308", "Matosinhos", "Municipal" },
                    { 106, "Feriado Municipal", "0113", "Oliveira de Azeméis", "Municipal" },
                    { 107, "Feriado Municipal", "1310", "Paredes", "Municipal" },
                    { 108, "Feriado Municipal", "1312", "Porto", "Municipal" },
                    { 109, "Feriado Municipal", "1313", "Póvoa de Varzim", "Municipal" },
                    { 110, "Feriado Municipal", "0109", "Santa Maria da Feira", "Municipal" },
                    { 111, "Feriado Municipal", "1314", "Santo Tirso", "Municipal" },
                    { 112, "Feriado Municipal", "0116", "São João da Madeira", "Municipal" },
                    { 113, "Feriado Municipal", "1318", "Trofa", "Municipal" },
                    { 114, "Feriado Municipal", "0119", "Vale de Cambra", "Municipal" },
                    { 115, "Feriado Municipal", "1315", "Valongo", "Municipal" },
                    { 116, "Feriado Municipal", "1316", "Vila do Conde", "Municipal" },
                    { 117, "Feriado Municipal", "1317", "Vila Nova de Gaia", "Municipal" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_circulacoes_trip_ids",
                table: "circulacoes",
                column: "trip_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_circulacao_horarios_tic_trip_id",
                table: "circulacao_horarios_tic",
                column: "trip_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendario_circulacoes_circulacao_id",
                table: "calendario_circulacoes",
                column: "circulacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendario_feriados_feriado_tipo_id",
                table: "calendario_feriados",
                column: "feriado_tipo_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendarios_owner_id",
                table: "calendarios",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_feriados_data_feriado_tipo_id",
                table: "feriados",
                columns: new[] { "data", "feriado_tipo_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_feriados_feriado_tipo_id",
                table: "feriados",
                column: "feriado_tipo_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "calendario_circulacoes");

            migrationBuilder.DropTable(
                name: "calendario_excecoes");

            migrationBuilder.DropTable(
                name: "calendario_feriados");

            migrationBuilder.DropTable(
                name: "feriados");

            migrationBuilder.DropTable(
                name: "calendarios");

            migrationBuilder.DropTable(
                name: "feriado_tipos");

            migrationBuilder.DropIndex(
                name: "ix_circulacoes_trip_ids",
                table: "circulacoes");

            migrationBuilder.DropIndex(
                name: "ix_circulacao_horarios_tic_trip_id",
                table: "circulacao_horarios_tic");

            migrationBuilder.DropColumn(
                name: "trip_ids",
                table: "circulacoes");

            migrationBuilder.DropColumn(
                name: "trip_id",
                table: "circulacao_horarios_tic");
        }
    }
}
