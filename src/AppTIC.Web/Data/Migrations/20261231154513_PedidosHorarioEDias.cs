using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTIC.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PedidosHorarioEDias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "horario_designacao",
                table: "pedidos_alteracao",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "horario_id",
                table: "pedidos_alteracao",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "retirar",
                table: "pedido_dias",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_pedidos_alteracao_horario_id",
                table: "pedidos_alteracao",
                column: "horario_id");

            migrationBuilder.AddForeignKey(
                name: "fk_pedidos_alteracao_horarios_horario_id",
                table: "pedidos_alteracao",
                column: "horario_id",
                principalTable: "horarios",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_pedidos_alteracao_horarios_horario_id",
                table: "pedidos_alteracao");

            migrationBuilder.DropIndex(
                name: "ix_pedidos_alteracao_horario_id",
                table: "pedidos_alteracao");

            migrationBuilder.DropColumn(
                name: "horario_designacao",
                table: "pedidos_alteracao");

            migrationBuilder.DropColumn(
                name: "horario_id",
                table: "pedidos_alteracao");

            migrationBuilder.DropColumn(
                name: "retirar",
                table: "pedido_dias");
        }
    }
}
