using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsPacientesEvaluacion.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AuditoriaFechas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConsultaInicial_FechaCreacion",
                table: "Pacientes",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConsultaInicial_FechaModificacion",
                table: "Pacientes",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaCreacion",
                table: "Pacientes",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaModificacion",
                table: "Pacientes",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaCreacion",
                table: "EvaluacionesSeguimiento",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaModificacion",
                table: "EvaluacionesSeguimiento",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            // S23: migración aditiva. Las columnas de la raíz y de las evaluaciones se completan
            // con su valor por defecto; las de la consulta inicial (opcional, misma tabla) solo en
            // las filas que ya tienen consulta, para no inventar una consulta inexistente.
            migrationBuilder.Sql(
                "UPDATE Pacientes SET ConsultaInicial_FechaCreacion = SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00'), " +
                "ConsultaInicial_FechaModificacion = SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00') " +
                "WHERE ConsultaInicial_Id IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConsultaInicial_FechaCreacion",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "ConsultaInicial_FechaModificacion",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "FechaCreacion",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "FechaModificacion",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "FechaCreacion",
                table: "EvaluacionesSeguimiento");

            migrationBuilder.DropColumn(
                name: "FechaModificacion",
                table: "EvaluacionesSeguimiento");
        }
    }
}
