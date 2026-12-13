using System.Text.Json;
using MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;
using MsPacientesEvaluacion.Application.ReadModels;
using MsPacientesEvaluacion.Domain.Errores;

namespace MsPacientesEvaluacion.Tests.IntegrationEvents;

// R-4: entrega.confirmada e incidencia_entrega.registrada alimentan el historial de entregas
// del paciente (uno por parada). Paciente desconocido o id ausente ⇒ excepción ⇒ DLQ (M3).
public class HistorialEntregasManejadoresTests
{
    private static readonly Guid PacienteId = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid ParadaId = Guid.Parse("b0000000-0000-0000-0000-000000000001");

    private static string EntregaConfirmada(Guid? pacienteId = null, string fechaHora = "2026-12-13T14:00:00Z", Guid? paradaId = null) =>
        JsonSerializer.Serialize(new
        {
            rutaId = Guid.Parse("c0000000-0000-0000-0000-000000000001"),
            paradaId = paradaId ?? ParadaId,
            paqueteId = Guid.Parse("d0000000-0000-0000-0000-000000000001"),
            pacienteId = pacienteId ?? PacienteId,
            pacienteNombre = "Ana Pérez",
            constancia = new
            {
                tipo = "FIRMA",
                urlEvidencia = "/evidencias/e1",
                receptorNombre = "Ana Pérez",
                fechaHora,
                coordenadasConfirmacion = (object?)null,
            },
        });

    private static string IncidenciaRegistrada(string fechaHora = "2026-12-13T13:00:00Z") =>
        JsonSerializer.Serialize(new
        {
            rutaId = Guid.Parse("c0000000-0000-0000-0000-000000000001"),
            paradaId = ParadaId,
            paqueteId = Guid.Parse("d0000000-0000-0000-0000-000000000001"),
            pacienteId = PacienteId,
            pacienteNombre = "Ana Pérez",
            contratoCateringId = Guid.Parse("f0000000-0000-0000-0000-000000000001"),
            motivo = "PACIENTE_AUSENTE",
            descripcion = "No había nadie",
            fechaHora,
            urlFoto = "/evidencias/e2",
        });

    [Fact]
    public async Task EntregaConfirmada_PacienteConocido_RegistraLaEntregaConSuConstancia()
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso(PacienteId);
        var manejador = new EntregaConfirmadaManejador(store);

        // Act
        await manejador.ManejarAsync(EntregaConfirmada(), CancellationToken.None);

        // Assert
        var entrega = Assert.Single(store.Entregas.Values);
        Assert.Equal(ParadaId, entrega.ParadaId);
        Assert.Equal(PacienteId, entrega.PacienteId);
        Assert.Equal(EntregaPaciente.Entregada, entrega.Resultado);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero), entrega.FechaHora);
        Assert.Equal("FIRMA", entrega.ConstanciaTipo);
        Assert.Equal("Ana Pérez", entrega.ReceptorNombre);
        Assert.Equal("/evidencias/e1", entrega.UrlEvidencia);
        Assert.Null(entrega.Motivo);
    }

    [Fact]
    public async Task IncidenciaRegistrada_PacienteConocido_RegistraLaIncidencia()
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso(PacienteId);
        var manejador = new IncidenciaEntregaRegistradaManejador(store);

        // Act
        await manejador.ManejarAsync(IncidenciaRegistrada(), CancellationToken.None);

        // Assert
        var entrega = Assert.Single(store.Entregas.Values);
        Assert.Equal(EntregaPaciente.ConIncidencia, entrega.Resultado);
        Assert.Equal("PACIENTE_AUSENTE", entrega.Motivo);
        Assert.Equal("No había nadie", entrega.Descripcion);
        Assert.Equal("/evidencias/e2", entrega.UrlFoto);
        Assert.Null(entrega.ConstanciaTipo);
    }

    [Fact]
    public async Task EntregaConfirmada_PacienteDesconocido_LanzaPacienteNoEncontradoYNoRegistra()
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso();
        var manejador = new EntregaConfirmadaManejador(store);

        // Act
        var error = await Assert.ThrowsAsync<DomainException>(() => manejador.ManejarAsync(EntregaConfirmada(), CancellationToken.None));

        // Assert
        Assert.Equal("PACIENTE_NO_ENCONTRADO", error.Codigo);
        Assert.Empty(store.Entregas);
    }

    [Fact]
    public async Task EntregaConfirmada_SinParadaId_ViolaElContrato()
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso(PacienteId);
        var manejador = new EntregaConfirmadaManejador(store);
        var json = EntregaConfirmada().Replace("\"paradaId\"", "\"otroCampo\"");

        // Act / Assert — ArgumentException ⇒ DLQ directa (M3)
        await Assert.ThrowsAnyAsync<ArgumentException>(() => manejador.ManejarAsync(json, CancellationToken.None));
        Assert.Empty(store.Entregas);
    }

    [Fact]
    public async Task EntregaConfirmada_PacienteIdVacio_ViolaElContrato()
    {
        // Arrange — D6: Guid.Empty no es un paciente
        var store = new HistorialEntregasStoreFalso(PacienteId, Guid.Empty);
        var manejador = new EntregaConfirmadaManejador(store);

        // Act / Assert
        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            manejador.ManejarAsync(EntregaConfirmada(pacienteId: Guid.Empty), CancellationToken.None));
        Assert.Empty(store.Entregas);
    }

    [Fact]
    public async Task IncidenciaConMotivoMasLargoQueSuColumna_ViolaElContrato()
    {
        // Arrange — un enum del productor nunca mide más de 50: si llega así, es un payload inválido (DLQ directa)
        var store = new HistorialEntregasStoreFalso(PacienteId);
        var manejador = new IncidenciaEntregaRegistradaManejador(store);
        var json = IncidenciaRegistrada().Replace("PACIENTE_AUSENTE", new string('X', EntregaPaciente.LongitudMaximaEnum + 1));

        // Act / Assert
        await Assert.ThrowsAnyAsync<ArgumentException>(() => manejador.ManejarAsync(json, CancellationToken.None));
        Assert.Empty(store.Entregas);
    }

    [Fact]
    public async Task MismaParadaDosVeces_ConservaUnSoloRegistro()
    {
        // Arrange — M6: reentrega con otro message_id
        var store = new HistorialEntregasStoreFalso(PacienteId);
        var manejador = new EntregaConfirmadaManejador(store);

        // Act
        await manejador.ManejarAsync(EntregaConfirmada(), CancellationToken.None);
        await manejador.ManejarAsync(EntregaConfirmada(), CancellationToken.None);

        // Assert
        Assert.Single(store.Entregas);
    }

    [Fact]
    public async Task IncidenciaYDespuesEntregaDeLaMismaParada_GanaElHechoMasReciente()
    {
        // Arrange — logística permite confirmar una parada que tuvo incidencia (I5); el orden de llegada no importa
        var store = new HistorialEntregasStoreFalso(PacienteId);

        // Act — llega primero la entrega (14:00) y después la incidencia anterior (13:00)
        await new EntregaConfirmadaManejador(store).ManejarAsync(EntregaConfirmada(), CancellationToken.None);
        await new IncidenciaEntregaRegistradaManejador(store).ManejarAsync(IncidenciaRegistrada(), CancellationToken.None);

        // Assert
        var entrega = Assert.Single(store.Entregas.Values);
        Assert.Equal(EntregaPaciente.Entregada, entrega.Resultado);
        Assert.Null(entrega.Motivo);
    }

    [Fact]
    public async Task EntregaPosteriorAUnaIncidencia_ReemplazaLaIncidencia()
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso(PacienteId);
        await new IncidenciaEntregaRegistradaManejador(store).ManejarAsync(IncidenciaRegistrada(), CancellationToken.None);

        // Act
        await new EntregaConfirmadaManejador(store).ManejarAsync(EntregaConfirmada(), CancellationToken.None);

        // Assert
        var entrega = Assert.Single(store.Entregas.Values);
        Assert.Equal(EntregaPaciente.Entregada, entrega.Resultado);
        Assert.Equal("FIRMA", entrega.ConstanciaTipo);
        Assert.Null(entrega.Motivo);
        Assert.Null(entrega.UrlFoto);
    }
}
