using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TempoEmbarqueImportacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "calculada",
                table: "horarios",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Nenhuma");

            migrationBuilder.AddColumn<int>(
                name: "tempo_embarque_minutos",
                table: "configuracoes_terminal",
                type: "integer",
                nullable: false,
                defaultValue: 14);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "calculada",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "tempo_embarque_minutos",
                table: "configuracoes_terminal");
        }
    }
}
