using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class VigenciaHorarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "vigencia_fim",
                table: "horarios",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "vigencia_inicio",
                table: "horarios",
                type: "date",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_horarios_vigencia",
                table: "horarios",
                sql: "vigencia_fim >= vigencia_inicio");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_horarios_vigencia",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "vigencia_fim",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "vigencia_inicio",
                table: "horarios");
        }
    }
}
