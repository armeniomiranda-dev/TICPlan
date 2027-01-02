using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ApiOperadoresEMatriculasD1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "desdobramento",
                table: "plano_viaturas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "origem",
                table: "plano_viaturas",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Simulacao");

            // Até aqui não se guardava a origem. Conta como indicada pelo operador a matrícula gravada por um utilizador de
            // operador; o resto pode ser da simulação e não deve sair na exportação.
            migrationBuilder.Sql("""
                UPDATE plano_viaturas p SET origem = 'Ecra'
                WHERE EXISTS (SELECT 1 FROM asp_net_users u WHERE u.operador_id IS NOT NULL AND lower(u.user_name) = lower(p.criado_por));
                UPDATE plano_viaturas p SET desdobramento = true
                WHERE EXISTS (SELECT 1 FROM plano_viaturas a WHERE a.data = p.data AND a.circulacao_id = p.circulacao_id
                    AND (a.origem = 'Ecra', -a.id) > (p.origem = 'Ecra', -p.id));
                ALTER TABLE plano_viaturas ALTER COLUMN origem DROP DEFAULT;
                """);

            migrationBuilder.CreateTable(
                name: "alertas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    mensagem = table.Column<string>(type: "text", nullable: false),
                    caminho = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lido_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    lido_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email_enviado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    email_tentativas = table.Column<int>(type: "integer", nullable: false),
                    email_proxima_tentativa = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    email_erro = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alertas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "api_clientes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    client_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_api_clientes", x => x.id);
                    table.ForeignKey(
                        name: "fk_api_clientes_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "matricula_registos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    registado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    circulacao_id = table.Column<int>(type: "integer", nullable: false),
                    viagem_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    operador_id = table.Column<int>(type: "integer", nullable: false),
                    acao = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    matricula = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    desdobramento = table.Column<bool>(type: "boolean", nullable: false),
                    origem = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    utilizador = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    api_cliente = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    endereco_ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matricula_registos", x => new { x.data, x.id });
                });

            migrationBuilder.CreateTable(
                name: "matriculas_d1",
                columns: table => new
                {
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    circulacao_id = table.Column<int>(type: "integer", nullable: false),
                    viagem_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    id_tic = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    linha = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    operador_id = table.Column<int>(type: "integer", nullable: false),
                    operador = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    origem = table.Column<string>(type: "text", nullable: true),
                    destino = table.Column<string>(type: "text", nullable: true),
                    entrada = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    saida = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    matricula = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    desdobramentos = table.Column<List<string>>(type: "text[]", nullable: false),
                    gerado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    retirado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    fechado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matriculas_d1", x => new { x.data, x.circulacao_id });
                });

            migrationBuilder.CreateTable(
                name: "open_iddict_applications",
                columns: table => new
                {
                    id = table.Column<string>(type: "text", nullable: false),
                    application_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    client_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    client_secret = table.Column<string>(type: "text", nullable: true),
                    client_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    consent_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    display_name = table.Column<string>(type: "text", nullable: true),
                    display_names = table.Column<string>(type: "text", nullable: true),
                    json_web_key_set = table.Column<string>(type: "text", nullable: true),
                    permissions = table.Column<string>(type: "text", nullable: true),
                    post_logout_redirect_uris = table.Column<string>(type: "text", nullable: true),
                    properties = table.Column<string>(type: "text", nullable: true),
                    redirect_uris = table.Column<string>(type: "text", nullable: true),
                    requirements = table.Column<string>(type: "text", nullable: true),
                    settings = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_iddict_applications", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "open_iddict_scopes",
                columns: table => new
                {
                    id = table.Column<string>(type: "text", nullable: false),
                    concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    descriptions = table.Column<string>(type: "text", nullable: true),
                    display_name = table.Column<string>(type: "text", nullable: true),
                    display_names = table.Column<string>(type: "text", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    properties = table.Column<string>(type: "text", nullable: true),
                    resources = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_iddict_scopes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "open_iddict_authorizations",
                columns: table => new
                {
                    id = table.Column<string>(type: "text", nullable: false),
                    application_id = table.Column<string>(type: "text", nullable: true),
                    concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    creation_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    properties = table.Column<string>(type: "text", nullable: true),
                    scopes = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    subject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_iddict_authorizations", x => x.id);
                    table.ForeignKey(
                        name: "fk_open_iddict_authorizations_open_iddict_applications_applica",
                        column: x => x.application_id,
                        principalTable: "open_iddict_applications",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "open_iddict_tokens",
                columns: table => new
                {
                    id = table.Column<string>(type: "text", nullable: false),
                    application_id = table.Column<string>(type: "text", nullable: true),
                    authorization_id = table.Column<string>(type: "text", nullable: true),
                    concurrency_token = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    creation_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    expiration_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    payload = table.Column<string>(type: "text", nullable: true),
                    properties = table.Column<string>(type: "text", nullable: true),
                    redemption_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reference_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    subject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    type = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_iddict_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_open_iddict_tokens_open_iddict_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "open_iddict_applications",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_open_iddict_tokens_open_iddict_authorizations_authorization",
                        column: x => x.authorization_id,
                        principalTable: "open_iddict_authorizations",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_alertas_criado_em",
                table: "alertas",
                column: "criado_em");

            migrationBuilder.CreateIndex(
                name: "ix_api_clientes_client_id",
                table: "api_clientes",
                column: "client_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_api_clientes_user_id",
                table: "api_clientes",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_matriculas_d1_operador_id_data",
                table: "matriculas_d1",
                columns: new[] { "operador_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_open_iddict_applications_client_id",
                table: "open_iddict_applications",
                column: "client_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_open_iddict_authorizations_application_id_status_subject_ty",
                table: "open_iddict_authorizations",
                columns: new[] { "application_id", "status", "subject", "type" });

            migrationBuilder.CreateIndex(
                name: "ix_open_iddict_scopes_name",
                table: "open_iddict_scopes",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_open_iddict_tokens_application_id_status_subject_type",
                table: "open_iddict_tokens",
                columns: new[] { "application_id", "status", "subject", "type" });

            migrationBuilder.CreateIndex(
                name: "ix_open_iddict_tokens_authorization_id",
                table: "open_iddict_tokens",
                column: "authorization_id");

            migrationBuilder.CreateIndex(
                name: "ix_open_iddict_tokens_reference_id",
                table: "open_iddict_tokens",
                column: "reference_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alertas");

            migrationBuilder.DropTable(
                name: "api_clientes");

            migrationBuilder.DropTable(
                name: "matricula_registos");

            migrationBuilder.DropTable(
                name: "matriculas_d1");

            migrationBuilder.DropTable(
                name: "open_iddict_scopes");

            migrationBuilder.DropTable(
                name: "open_iddict_tokens");

            migrationBuilder.DropTable(
                name: "open_iddict_authorizations");

            migrationBuilder.DropTable(
                name: "open_iddict_applications");

            migrationBuilder.DropColumn(
                name: "desdobramento",
                table: "plano_viaturas");

            migrationBuilder.DropColumn(
                name: "origem",
                table: "plano_viaturas");
        }
    }
}
