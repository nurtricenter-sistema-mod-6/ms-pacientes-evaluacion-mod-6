using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// R-4: entrega.confirmada e incidencia_entrega.registrada (ms-logistica) alimentan el historial de
// entregas, guardado junto con la fila del inbox (M5), y GET /api/pacientes/{id}/entregas lo expone (S4).
[Collection(ApiCollection.Nombre)]
public class HistorialEntregasIntegrationTests
{
    private readonly PacientesApiFactory _factory;
    private readonly HttpClient _admin;

    public HistorialEntregasIntegrationTests(PacientesApiFactory factory)
    {
        _factory = factory;
        _admin = factory.ClienteCon("admin");
    }

    private static string EntregaConfirmada(Guid pacienteId, Guid paradaId, string fechaHora = "2026-12-13T14:00:00") =>
        JsonSerializer.Serialize(new
        {
            rutaId = Guid.NewGuid(),
            paradaId,
            paqueteId = Guid.NewGuid(),
            pacienteId,
            pacienteNombre = "Luis Ramírez",
            constancia = new
            {
                tipo = "FIRMA",
                urlEvidencia = "/evidencias/1",
                receptorNombre = "Luis Ramírez",
                fechaHora,
                coordenadasConfirmacion = (object?)null,
            },
        });

    private static string IncidenciaRegistrada(Guid pacienteId, Guid paradaId, string fechaHora = "2026-12-12T13:00:00") =>
        JsonSerializer.Serialize(new
        {
            rutaId = Guid.NewGuid(),
            paradaId,
            paqueteId = Guid.NewGuid(),
            pacienteId,
            pacienteNombre = "Luis Ramírez",
            contratoCateringId = Guid.NewGuid(),
            motivo = "PACIENTE_AUSENTE",
            descripcion = "No había nadie",
            fechaHora,
            urlFoto = (string?)null,
        });

    private async Task<ResultadoProceso> ProcesarAsync(string routingKey, string json, string? messageId = null)
    {
        using var scope = _factory.Services.CreateScope();
        var procesador = new ProcesadorMensajeIntegracion(
            scope.ServiceProvider.GetRequiredService<PacientesDbContext>(),
            scope.ServiceProvider.GetServices<IManejadorEventoIntegracion>(),
            TimeProvider.System);
        return await procesador.ProcesarAsync(routingKey, messageId ?? Guid.NewGuid().ToString(), json, CancellationToken.None);
    }

    private async Task<(int Entregas, int Inbox)> ContarAsync(Guid paradaId, string messageId)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PacientesDbContext>();
        return (await context.HistorialEntregas.CountAsync(e => e.ParadaId == paradaId),
                await context.EventosProcesados.CountAsync(e => e.MessageId == messageId));
    }

    private static async Task<List<JsonElement>> EntregasAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("entregas").EnumerateArray().ToList();

    [Fact]
    public async Task EntregaConfirmada_GuardaLaEntregaYElInboxEnUnaTransaccion()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var paradaId = Guid.NewGuid();
        var messageId = Guid.NewGuid().ToString();

        // Act
        var resultado = await ProcesarAsync("entrega.confirmada", EntregaConfirmada(pacienteId, paradaId), messageId);

        // Assert
        Assert.Equal(ResultadoProceso.Procesado, resultado);
        Assert.Equal((1, 1), await ContarAsync(paradaId, messageId));
    }

    [Fact]
    public async Task MismaParadaConOtroMessageId_ConservaUnaSolaEntrega()
    {
        // Arrange — M6: la reentrega con otro message_id no duplica el efecto
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var paradaId = Guid.NewGuid();
        await ProcesarAsync("entrega.confirmada", EntregaConfirmada(pacienteId, paradaId));

        // Act
        var resultado = await ProcesarAsync("entrega.confirmada", EntregaConfirmada(pacienteId, paradaId));

        // Assert
        Assert.Equal(ResultadoProceso.Procesado, resultado);
        Assert.Equal(1, (await ContarAsync(paradaId, "-")).Entregas);
    }

    [Fact]
    public async Task PacienteDesconocido_LanzaPacienteNoEncontradoYNoGuardaNada()
    {
        // Arrange
        var paradaId = Guid.NewGuid();
        var messageId = Guid.NewGuid().ToString();

        // Act — DomainException ⇒ DLQ directa (M3)
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            ProcesarAsync("entrega.confirmada", EntregaConfirmada(Guid.NewGuid(), paradaId), messageId));

        // Assert
        Assert.Equal("PACIENTE_NO_ENCONTRADO", error.Codigo);
        Assert.Equal((0, 0), await ContarAsync(paradaId, messageId));
    }

    [Fact]
    public async Task EventosRetirados_YaNoTienenManejador()
    {
        // Arrange — R-4: los eventos que solo iban al log son informativos para pacientes (M8)
        var claves = new[] { "servicio.contratado", "contrato.cancelado", "contrato.completado", "orden.cancelada", "calendario.completado" };

        // Act
        var resultados = new List<ResultadoProceso>();
        foreach (var clave in claves)
            resultados.Add(await ProcesarAsync(clave, "{}"));

        // Assert
        Assert.All(resultados, r => Assert.Equal(ResultadoProceso.SinManejador, r));
    }

    [Fact]
    public async Task IncidenciaConTextosLargos_SeGuardaCompleta()
    {
        // Arrange — logística guarda descripción, receptor y URLs como texto sin límite: el historial no los corta
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var paradaId = Guid.NewGuid();
        var descripcion = new string('d', 4000);
        var urlFoto = "/evidencias/" + new string('u', 1000);
        var json = JsonSerializer.Serialize(new
        {
            rutaId = Guid.NewGuid(),
            paradaId,
            paqueteId = Guid.NewGuid(),
            pacienteId,
            pacienteNombre = "Luis Ramírez",
            contratoCateringId = Guid.NewGuid(),
            motivo = "OTRO",
            descripcion,
            fechaHora = "2026-12-13T13:00:00",
            urlFoto,
        });

        // Act
        var resultado = await ProcesarAsync("incidencia_entrega.registrada", json);

        // Assert
        Assert.Equal(ResultadoProceso.Procesado, resultado);
        using var scope = _factory.Services.CreateScope();
        var guardada = await scope.ServiceProvider.GetRequiredService<PacientesDbContext>()
            .HistorialEntregas.AsNoTracking().SingleAsync(e => e.ParadaId == paradaId);
        Assert.Equal(descripcion, guardada.Descripcion);
        Assert.Equal(urlFoto, guardada.UrlFoto);
    }

    [Fact]
    public async Task GetEntregas_PacientePropio_Retorna200ConLaMasRecientePrimero()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var paradaEntregada = Guid.NewGuid();
        var paradaConIncidencia = Guid.NewGuid();
        await ProcesarAsync("entrega.confirmada", EntregaConfirmada(pacienteId, paradaEntregada, "2026-12-13T14:00:00"));
        await ProcesarAsync("incidencia_entrega.registrada", IncidenciaRegistrada(pacienteId, paradaConIncidencia, "2026-12-12T13:00:00"));

        // Act
        var response = await _factory.ClienteCon("paciente", pacienteId.ToString()).GetAsync($"/api/pacientes/{pacienteId}/entregas");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entregas = await EntregasAsync(response);
        Assert.Equal(2, entregas.Count);

        var entregada = entregas[0];
        Assert.Equal(paradaEntregada, entregada.GetProperty("paradaId").GetGuid());
        Assert.Equal("ENTREGADA", entregada.GetProperty("resultado").GetString());
        Assert.Equal("2026-12-13T10:00:00-04:00", entregada.GetProperty("fechaHora").GetString());
        Assert.Equal("FIRMA", entregada.GetProperty("constancia").GetProperty("tipo").GetString());
        Assert.Equal(JsonValueKind.Null, entregada.GetProperty("incidencia").ValueKind);
        Assert.EndsWith("-04:00", entregada.GetProperty("fechaCreacion").GetString());

        var incidencia = entregas[1];
        Assert.Equal("INCIDENCIA", incidencia.GetProperty("resultado").GetString());
        Assert.Equal("PACIENTE_AUSENTE", incidencia.GetProperty("incidencia").GetProperty("motivo").GetString());
        Assert.Equal(JsonValueKind.Null, incidencia.GetProperty("constancia").ValueKind);
    }

    [Fact]
    public async Task GetEntregas_PacienteSinEntregas_Retorna200ConListaVacia()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("nutricionista").GetAsync($"/api/pacientes/{pacienteId}/entregas");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await EntregasAsync(response));
    }

    [Fact]
    public async Task GetEntregas_DeOtroPaciente_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("paciente", Guid.NewGuid().ToString()).GetAsync($"/api/pacientes/{pacienteId}/entregas");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ACCESO_DENEGADO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task GetEntregas_PacienteInexistente_Retorna400PacienteNoEncontrado()
    {
        // Act
        var response = await _admin.GetAsync($"/api/pacientes/{Guid.NewGuid()}/entregas");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("PACIENTE_NO_ENCONTRADO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task GetEntregas_IdMalFormado_Retorna400IdInvalido()
    {
        // Act
        var response = await _admin.GetAsync("/api/pacientes/no-es-guid/entregas");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("ID_INVALIDO", await ApiHelpers.LeerCodigoAsync(response));
    }
}
