using System.Text.Json;
using MsPacientesEvaluacion.Application.IntegrationEvents;
using MsPacientesEvaluacion.Infrastructure.Messaging;

namespace MsPacientesEvaluacion.Tests.Contrato;

// K4 (INC-18): cada evento publicado se serializa como lo hace el outbox (JsonEventos) y se
// compara con los campos del catálogo (ESTADO-IMPLEMENTACION.md §5), en camelCase (M7).
public class EventosPublicadosContractTests
{
    private static JsonElement Serializar(object evento) =>
        JsonDocument.Parse(JsonSerializer.Serialize(evento, evento.GetType(), JsonEventos.Opciones)).RootElement;

    private static string[] Campos(JsonElement objeto) =>
        objeto.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    [Fact]
    public void PacienteRegistrado_SeSerializaConLosCamposDelCatalogo()
    {
        // Arrange
        var pacienteId = Guid.Parse("a0000000-0000-0000-0000-000000000001");
        var evento = new PacienteRegistradoIntegrationEvent(
            pacienteId, "Ana Pérez", "1234567",
            new ContactoPaciente("70000000", "ana@correo.bo", "Calle 1"),
            new DateTime(2026, 3, 12, 14, 0, 0, DateTimeKind.Utc));

        // Act
        var json = Serializar(evento);

        // Assert
        Assert.Equal(new[] { "contacto", "fechaRegistro", "nombre", "nroIdentificacion", "pacienteId" }, Campos(json));
        Assert.Equal(new[] { "direccion", "email", "telefono" }, Campos(json.GetProperty("contacto")));
        Assert.Equal(pacienteId.ToString(), json.GetProperty("pacienteId").GetString());
        Assert.Equal("Ana Pérez", json.GetProperty("nombre").GetString());
        Assert.Equal("1234567", json.GetProperty("nroIdentificacion").GetString());
        Assert.Equal("ana@correo.bo", json.GetProperty("contacto").GetProperty("email").GetString());
    }

    [Fact]
    public void EvaluacionRegistrada_SeSerializaConLosCamposDelCatalogo()
    {
        // Arrange
        var pacienteId = Guid.Parse("a0000000-0000-0000-0000-000000000001");
        var evaluacionId = Guid.Parse("e0000000-0000-0000-0000-000000000001");
        var evento = new EvaluacionRegistradaIntegrationEvent(pacienteId, evaluacionId, new DateOnly(2026, 3, 12), "CONTROL");

        // Act
        var json = Serializar(evento);

        // Assert
        Assert.Equal(new[] { "evaluacionId", "fecha", "pacienteId", "tipo" }, Campos(json));
        Assert.Equal(pacienteId.ToString(), json.GetProperty("pacienteId").GetString());
        Assert.Equal(evaluacionId.ToString(), json.GetProperty("evaluacionId").GetString());
        Assert.Equal("2026-03-12", json.GetProperty("fecha").GetString());
        Assert.Equal("CONTROL", json.GetProperty("tipo").GetString());
    }
}
