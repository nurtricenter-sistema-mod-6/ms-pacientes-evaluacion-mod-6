using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsPacientesEvaluacion.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AgregarHistorialEntregas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HistorialEntregas",
                columns: table => new
                {
                    ParadaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RutaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaqueteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Resultado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FechaHora = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConstanciaTipo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ReceptorNombre = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UrlEvidencia = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Descripcion = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    UrlFoto = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FechaCreacion = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FechaModificacion = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistorialEntregas", x => x.ParadaId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HistorialEntregas_PacienteId_FechaHora",
                table: "HistorialEntregas",
                columns: new[] { "PacienteId", "FechaHora" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HistorialEntregas");
        }
    }
}
