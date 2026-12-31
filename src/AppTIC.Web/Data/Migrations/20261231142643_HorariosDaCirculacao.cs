using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class HorariosDaCirculacao : Migration
    {
        /// <summary>Horas, trip_id e percurso de cada dia, como a aplicação os lia: os do período desse dia ou, sem período, os da circulação.</summary>
        private const string CopiarAntes = """
            CREATE TEMP TABLE _dias ON COMMIT DROP AS
            SELECT d.circulacao_id, d.data, p.id IS NOT NULL AS com_periodo,
                   CASE WHEN p.id IS NULL THEN c.chegada ELSE p.chegada END AS chegada,
                   CASE WHEN p.id IS NULL THEN c.partida ELSE p.partida END AS partida,
                   CASE WHEN p.id IS NULL THEN CASE WHEN cardinality(c.trip_ids) = 1 THEN left(c.trip_ids[1], 100) END ELSE p.trip_id END AS trip_id
              FROM circulacao_dias d
              JOIN circulacoes c ON c.id = d.circulacao_id
              LEFT JOIN LATERAL (SELECT h.* FROM circulacao_horarios_tic h
                                  WHERE h.circulacao_id = d.circulacao_id AND d.data BETWEEN h.data_inicio AND h.data_fim
                                  ORDER BY h.id LIMIT 1) p ON true;
            CREATE INDEX ON _dias (circulacao_id, data);
            ANALYZE _dias;
            CREATE TEMP TABLE _percursos ON COMMIT DROP AS SELECT circulacao_id, sequencia, paragem_id FROM percursos;
            DELETE FROM percursos;
            """;

        private const string PassarParaHorarios = """
            -- Um horário por cada combinação diferente de chegada, partida e trip_id da circulação.
            INSERT INTO horarios (circulacao_id, codigo, chegada, partida, trip_id, origem, registado_em)
            SELECT circulacao_id, 'H' || row_number() OVER (PARTITION BY circulacao_id ORDER BY min(desde) NULLS LAST, min(ordem)),
                   chegada, partida, trip_id, max(origem), min(registado_em)
              FROM (SELECT circulacao_id, chegada, partida, trip_id, origem, registado_em, data_inicio AS desde, id AS ordem
                      FROM circulacao_horarios_tic
                    UNION ALL
                    -- As horas da própria circulação, se não tiver períodos ou se tiver dias fora deles.
                    SELECT c.id, c.chegada, c.partida, CASE WHEN cardinality(c.trip_ids) = 1 THEN left(c.trip_ids[1], 100) END,
                           CASE WHEN c.gtfs_feed_id IS NOT NULL THEN 'Gtfs' WHEN c.importacao_id IS NOT NULL THEN 'Excel' ELSE 'Manual' END,
                           now(), f.desde, 0
                      FROM circulacoes c
                      LEFT JOIN (SELECT circulacao_id, min(data) AS desde FROM _dias WHERE NOT com_periodo GROUP BY circulacao_id) f ON f.circulacao_id = c.id
                     WHERE f.desde IS NOT NULL OR NOT EXISTS (SELECT 1 FROM circulacao_horarios_tic h WHERE h.circulacao_id = c.id)) x
             GROUP BY circulacao_id, chegada, partida, trip_id;
            ANALYZE horarios;

            INSERT INTO percursos (horario_id, sequencia, paragem_id)
            SELECT h.id, p.sequencia, p.paragem_id FROM _percursos p JOIN horarios h ON h.circulacao_id = p.circulacao_id;

            UPDATE circulacao_dias d SET horario_id = h.id
              FROM _dias x JOIN horarios h ON h.circulacao_id = x.circulacao_id AND h.chegada IS NOT DISTINCT FROM x.chegada
                   AND h.partida IS NOT DISTINCT FROM x.partida AND h.trip_id IS NOT DISTINCT FROM x.trip_id
             WHERE d.circulacao_id = x.circulacao_id AND d.data = x.data;

            -- Calendários: os horários dos dias que o serviço (a circulação, em todos os anos) tem no período do calendário.
            -- Se as horas mudarem a meio, cada horário fica ligado só à sua parte (de/ate).
            WITH servicos AS (
                SELECT DISTINCT ON (cc.calendario_id, c.owner_id, c.operador_id, c.viagem_id)
                       cc.calendario_id, cc.circulacao_id, c.owner_id, c.operador_id, c.viagem_id, k.data_inicio, k.data_fim
                  FROM calendario_circulacoes cc JOIN circulacoes c ON c.id = cc.circulacao_id JOIN calendarios k ON k.id = cc.calendario_id
                 ORDER BY cc.calendario_id, c.owner_id, c.operador_id, c.viagem_id, cc.circulacao_id
            ), conteudos AS (
                SELECT h.id, concat_ws('|', coalesce(h.chegada::text, '-'), coalesce(h.partida::text, '-'), coalesce(h.trip_id, '-'),
                       (SELECT string_agg(p.paragem_id::text, ',' ORDER BY p.sequencia) FROM percursos p WHERE p.horario_id = h.id)) AS conteudo
                  FROM horarios h
            ), dias AS (
                SELECT s.calendario_id, s.circulacao_id, d.data, d.horario_id, k.conteudo,
                       lag(k.conteudo) OVER (PARTITION BY s.calendario_id, s.circulacao_id ORDER BY d.data, d.circulacao_id) AS anterior
                  FROM servicos s
                  JOIN circulacoes c ON c.owner_id = s.owner_id AND c.operador_id = s.operador_id AND c.viagem_id = s.viagem_id
                  JOIN circulacao_dias d ON d.circulacao_id = c.id AND d.data BETWEEN s.data_inicio AND s.data_fim
                  JOIN conteudos k ON k.id = d.horario_id
            ), partes AS (
                SELECT calendario_id, circulacao_id, horario_id, data,
                       lag(data) OVER w AS antes, lead(data) OVER w AS depois
                  FROM dias WHERE conteudo IS DISTINCT FROM anterior
                WINDOW w AS (PARTITION BY calendario_id, circulacao_id ORDER BY data)
            )
            INSERT INTO calendario_horarios (calendario_id, horario_id, de, ate)
            SELECT calendario_id, horario_id, CASE WHEN antes IS NOT NULL THEN data END, depois - 1 FROM partes
            UNION ALL
            -- Sem dias no período: o horário com as horas em vigor.
            SELECT s.calendario_id, (SELECT h.id FROM horarios h JOIN circulacoes c ON c.id = h.circulacao_id WHERE c.id = s.circulacao_id
                                      ORDER BY (h.chegada IS NOT DISTINCT FROM c.chegada AND h.partida IS NOT DISTINCT FROM c.partida) DESC, h.id DESC LIMIT 1), NULL, NULL
              FROM servicos s WHERE NOT EXISTS (SELECT 1 FROM partes p WHERE p.calendario_id = s.calendario_id AND p.circulacao_id = s.circulacao_id);

            DO $verificar$
            DECLARE n bigint;
            BEGIN
                SELECT count(*) INTO n FROM circulacao_dias d
                  LEFT JOIN _dias x ON x.circulacao_id = d.circulacao_id AND x.data = d.data
                  LEFT JOIN horarios h ON h.id = d.horario_id AND h.circulacao_id = d.circulacao_id
                 WHERE h.id IS NULL OR x.data IS NULL OR h.chegada IS DISTINCT FROM x.chegada OR h.partida IS DISTINCT FROM x.partida OR h.trip_id IS DISTINCT FROM x.trip_id;
                IF n > 0 THEN RAISE EXCEPTION 'Migração anulada: % dia(s) ficariam sem horário ou com horas diferentes.', n; END IF;
                SELECT count(*) INTO n FROM circulacoes c WHERE NOT EXISTS (SELECT 1 FROM horarios h WHERE h.circulacao_id = c.id);
                IF n > 0 THEN RAISE EXCEPTION 'Migração anulada: % circulação(ões) ficariam sem horário.', n; END IF;
            END $verificar$;

            -- Conclui as verificações das chaves antes de voltar a alterar as tabelas.
            SET CONSTRAINTS ALL IMMEDIATE;
            """;

        /// <summary>Ao reverter, a circulação fica com um só percurso (o do horário com as horas em vigor); as designações perdem-se.</summary>
        private const string CopiarAntesDeReverter = """
            CREATE TEMP TABLE _periodos ON COMMIT DROP AS
            SELECT circulacao_id, horario_id, min(data) AS data_inicio, max(data) AS data_fim
              FROM (SELECT circulacao_id, data, horario_id, row_number() OVER (PARTITION BY circulacao_id ORDER BY data)
                           - row_number() OVER (PARTITION BY circulacao_id, horario_id ORDER BY data) AS grupo FROM circulacao_dias) x
             GROUP BY circulacao_id, horario_id, grupo;
            CREATE TEMP TABLE _horarios ON COMMIT DROP AS SELECT * FROM horarios;
            CREATE TEMP TABLE _ligacoes ON COMMIT DROP AS
            SELECT DISTINCT l.calendario_id, h.circulacao_id FROM calendario_horarios l JOIN horarios h ON h.id = l.horario_id;
            CREATE TEMP TABLE _percursos ON COMMIT DROP AS
            SELECT v.circulacao_id, p.sequencia, p.paragem_id
              FROM (SELECT DISTINCT ON (h.circulacao_id) h.circulacao_id, h.id FROM horarios h JOIN circulacoes c ON c.id = h.circulacao_id
                     ORDER BY h.circulacao_id, (h.chegada IS NOT DISTINCT FROM c.chegada AND h.partida IS NOT DISTINCT FROM c.partida) DESC, h.id) v
              JOIN percursos p ON p.horario_id = v.id;
            DELETE FROM percursos;
            """;

        private const string Reverter = """
            INSERT INTO circulacao_horarios_tic (circulacao_id, chegada, partida, trip_id, origem, registado_em, data_inicio, data_fim)
            SELECT p.circulacao_id, h.chegada, h.partida, h.trip_id, h.origem, h.registado_em, p.data_inicio, p.data_fim
              FROM _periodos p JOIN _horarios h ON h.id = p.horario_id ORDER BY p.circulacao_id, p.data_inicio;
            INSERT INTO calendario_circulacoes (calendario_id, circulacao_id) SELECT calendario_id, circulacao_id FROM _ligacoes;
            INSERT INTO percursos (circulacao_id, sequencia, paragem_id) SELECT circulacao_id, sequencia, paragem_id FROM _percursos;
            SET CONSTRAINTS ALL IMMEDIATE;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_percursos_circulacoes_circulacao_id",
                table: "percursos");

            // As horas de cada dia não mudam: o fim deste método confirma-o e, se não for verdade, anula a migração.
            migrationBuilder.Sql(CopiarAntes);

            migrationBuilder.RenameColumn(
                name: "circulacao_id",
                table: "percursos",
                newName: "horario_id");

            migrationBuilder.AddColumn<int>(
                name: "horario_id",
                table: "circulacao_dias",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "horarios",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    circulacao_id = table.Column<int>(type: "integer", nullable: false),
                    codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    designacao = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    chegada = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    partida = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    trip_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    origem = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    registado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_horarios", x => x.id);
                    table.UniqueConstraint("ak_horarios_id_circulacao_id", x => new { x.id, x.circulacao_id });
                    table.ForeignKey(
                        name: "fk_horarios_circulacoes_circulacao_id",
                        column: x => x.circulacao_id,
                        principalTable: "circulacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendario_horarios",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    calendario_id = table.Column<int>(type: "integer", nullable: false),
                    horario_id = table.Column<int>(type: "integer", nullable: false),
                    de = table.Column<DateOnly>(type: "date", nullable: true),
                    ate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendario_horarios", x => x.id);
                    table.CheckConstraint("ck_calendario_horarios_periodo", "ate >= de");
                    table.ForeignKey(
                        name: "fk_calendario_horarios_calendarios_calendario_id",
                        column: x => x.calendario_id,
                        principalTable: "calendarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_calendario_horarios_horarios_horario_id",
                        column: x => x.horario_id,
                        principalTable: "horarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql(PassarParaHorarios);

            migrationBuilder.DropTable(
                name: "calendario_circulacoes");

            migrationBuilder.DropTable(
                name: "circulacao_horarios_tic");

            migrationBuilder.AlterColumn<int>(
                name: "horario_id",
                table: "circulacao_dias",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_circulacao_dias_horario_id_circulacao_id",
                table: "circulacao_dias",
                columns: new[] { "horario_id", "circulacao_id" });

            migrationBuilder.CreateIndex(
                name: "ix_calendario_horarios_calendario_id_horario_id",
                table: "calendario_horarios",
                columns: new[] { "calendario_id", "horario_id" });

            migrationBuilder.CreateIndex(
                name: "ix_calendario_horarios_horario_id",
                table: "calendario_horarios",
                column: "horario_id");

            migrationBuilder.CreateIndex(
                name: "ix_horarios_circulacao_id_codigo",
                table: "horarios",
                columns: new[] { "circulacao_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_horarios_trip_id",
                table: "horarios",
                column: "trip_id");

            migrationBuilder.AddForeignKey(
                name: "fk_circulacao_dias_horarios_horario_id_circulacao_id",
                table: "circulacao_dias",
                columns: new[] { "horario_id", "circulacao_id" },
                principalTable: "horarios",
                principalColumns: new[] { "id", "circulacao_id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_percursos_horarios_horario_id",
                table: "percursos",
                column: "horario_id",
                principalTable: "horarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_circulacao_dias_horarios_horario_id_circulacao_id",
                table: "circulacao_dias");

            migrationBuilder.DropForeignKey(
                name: "fk_percursos_horarios_horario_id",
                table: "percursos");

            migrationBuilder.Sql(CopiarAntesDeReverter);

            migrationBuilder.DropTable(
                name: "calendario_horarios");

            migrationBuilder.DropTable(
                name: "horarios");

            migrationBuilder.DropIndex(
                name: "ix_circulacao_dias_horario_id_circulacao_id",
                table: "circulacao_dias");

            migrationBuilder.DropColumn(
                name: "horario_id",
                table: "circulacao_dias");

            migrationBuilder.RenameColumn(
                name: "horario_id",
                table: "percursos",
                newName: "circulacao_id");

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
                name: "circulacao_horarios_tic",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    circulacao_id = table.Column<int>(type: "integer", nullable: false),
                    chegada = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    data_fim = table.Column<DateOnly>(type: "date", nullable: false),
                    data_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    origem = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    partida = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    registado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    trip_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_circulacao_horarios_tic", x => x.id);
                    table.CheckConstraint("ck_circulacao_horarios_tic_periodo", "data_fim >= data_inicio");
                    table.ForeignKey(
                        name: "fk_circulacao_horarios_tic_circulacoes_circulacao_id",
                        column: x => x.circulacao_id,
                        principalTable: "circulacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql(Reverter);

            migrationBuilder.CreateIndex(
                name: "ix_calendario_circulacoes_circulacao_id",
                table: "calendario_circulacoes",
                column: "circulacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_circulacao_horarios_tic_circulacao_id_data_inicio",
                table: "circulacao_horarios_tic",
                columns: new[] { "circulacao_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "ix_circulacao_horarios_tic_trip_id",
                table: "circulacao_horarios_tic",
                column: "trip_id");

            migrationBuilder.AddForeignKey(
                name: "fk_percursos_circulacoes_circulacao_id",
                table: "percursos",
                column: "circulacao_id",
                principalTable: "circulacoes",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
