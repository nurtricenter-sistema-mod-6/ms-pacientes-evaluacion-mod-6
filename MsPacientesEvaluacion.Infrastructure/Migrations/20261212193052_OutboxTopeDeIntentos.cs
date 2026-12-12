using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsPacientesEvaluacion.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OutboxTopeDeIntentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_ProcesadoEn",
                table: "OutboxMessages");

            migrationBuilder.AddColumn<DateTime>(
                name: "FallidoEn",
                table: "OutboxMessages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Intentos",
                table: "OutboxMessages",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "UltimoError",
                table: "OutboxMessages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_ProcesadoEn_FallidoEn_OcurridoEn",
                table: "OutboxMessages",
                columns: new[] { "ProcesadoEn", "FallidoEn", "OcurridoEn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_ProcesadoEn_FallidoEn_OcurridoEn",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "FallidoEn",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "Intentos",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "UltimoError",
                table: "OutboxMessages");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_ProcesadoEn",
                table: "OutboxMessages",
                column: "ProcesadoEn");
        }
    }
}
