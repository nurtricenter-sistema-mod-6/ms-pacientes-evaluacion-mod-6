using MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;
using MsPacientesEvaluacion.Application.ReadModels;
using MsPacientesEvaluacion.Tests.IntegrationEvents;

namespace MsPacientesEvaluacion.Tests.Contrato;

// K4: cada evento consumido con efecto se lee con los campos del catálogo de eventos del sistema
// (ESTADO-IMPLEMENTACION.md §5). El productor es ms-logistica (.NET, camelCase, enums como texto);
// M7: el consumidor tolera también snake_case.
public class EventosConsumidosContractTests
{
    private static readonly Guid PacienteId = Guid.Parse("a0000000-0000-0000-0000-000000000001");

    private const string EntregaConfirmadaCamel = """
        {"rutaId":"c0000000-0000-0000-0000-000000000001","paradaId":"b0000000-0000-0000-0000-000000000001",
         "paqueteId":"d0000000-0000-0000-0000-000000000001","pacienteId":"a0000000-0000-0000-0000-000000000001",
         "pacienteNombre":"Ana Pérez",
         "constancia":{"tipo":"FOTO","urlEvidencia":"/evidencias/9","receptorNombre":"Luis","fechaHora":"2026-12-13T14:00:00",
                       "coordenadasConfirmacion":{"latitud":-17.78,"longitud":-63.18}}}
        """;

    private const string EntregaConfirmadaSnake = """
        {"ruta_id":"c0000000-0000-0000-0000-000000000001","parada_id":"b0000000-0000-0000-0000-000000000001",
         "paquete_id":"d0000000-0000-0000-0000-000000000001","paciente_id":"a0000000-0000-0000-0000-000000000001",
         "paciente_nombre":"Ana Pérez",
         "constancia":{"tipo":"FOTO","url_evidencia":"/evidencias/9","receptor_nombre":"Luis","fecha_hora":"2026-12-13T14:00:00Z",
                       "coordenadas_confirmacion":null}}
        """;

    private const string IncidenciaCamel = """
        {"rutaId":"c0000000-0000-0000-0000-000000000001","paradaId":"b0000000-0000-0000-0000-000000000002",
         "paqueteId":"d0000000-0000-0000-0000-000000000002","pacienteId":"a0000000-0000-0000-0000-000000000001",
         "pacienteNombre":"Ana Pérez","contratoCateringId":"f0000000-0000-0000-0000-000000000001",
         "motivo":"PAQUETE_DANADO","descripcion":"Caja rota","fechaHora":"2026-12-13T15:00:00","urlFoto":null}
        """;

    private const string IncidenciaSnake = """
        {"ruta_id":"c0000000-0000-0000-0000-000000000001","parada_id":"b0000000-0000-0000-0000-000000000002",
         "paquete_id":"d0000000-0000-0000-0000-000000000002","paciente_id":"a0000000-0000-0000-0000-000000000001",
         "paciente_nombre":"Ana Pérez","contrato_catering_id":"f0000000-0000-0000-0000-000000000001",
         "motivo":"PAQUETE_DANADO","descripcion":"Caja rota","fecha_hora":"2026-12-13T15:00:00Z","url_foto":"/evidencias/10"}
        """;

    [Theory]
    [InlineData(EntregaConfirmadaCamel)]
    [InlineData(EntregaConfirmadaSnake)]
    public async Task EntregaConfirmada_SeLeeConLosCamposDelCatalogo(string payload)
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso(PacienteId);

        // Act
        await new EntregaConfirmadaManejador(store).ManejarAsync(payload, CancellationToken.None);

        // Assert — la fecha sin zona del productor .NET es UTC (DateTime del TimeProvider)
        var entrega = Assert.Single(store.Entregas.Values);
        Assert.Equal(Guid.Parse("b0000000-0000-0000-0000-000000000001"), entrega.ParadaId);
        Assert.Equal(Guid.Parse("c0000000-0000-0000-0000-000000000001"), entrega.RutaId);
        Assert.Equal(Guid.Parse("d0000000-0000-0000-0000-000000000001"), entrega.PaqueteId);
        Assert.Equal(PacienteId, entrega.PacienteId);
        Assert.Equal(EntregaPaciente.Entregada, entrega.Resultado);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero), entrega.FechaHora);
        Assert.Equal("FOTO", entrega.ConstanciaTipo);
        Assert.Equal("Luis", entrega.ReceptorNombre);
        Assert.Equal("/evidencias/9", entrega.UrlEvidencia);
    }

    [Theory]
    [InlineData(IncidenciaCamel, null)]
    [InlineData(IncidenciaSnake, "/evidencias/10")]
    public async Task IncidenciaEntregaRegistrada_SeLeeConLosCamposDelCatalogo(string payload, string? urlFoto)
    {
        // Arrange
        var store = new HistorialEntregasStoreFalso(PacienteId);

        // Act
        await new IncidenciaEntregaRegistradaManejador(store).ManejarAsync(payload, CancellationToken.None);

        // Assert
        var entrega = Assert.Single(store.Entregas.Values);
        Assert.Equal(Guid.Parse("b0000000-0000-0000-0000-000000000002"), entrega.ParadaId);
        Assert.Equal(EntregaPaciente.ConIncidencia, entrega.Resultado);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 15, 0, 0, TimeSpan.Zero), entrega.FechaHora);
        Assert.Equal("PAQUETE_DANADO", entrega.Motivo);
        Assert.Equal("Caja rota", entrega.Descripcion);
        Assert.Equal(urlFoto, entrega.UrlFoto);
    }
}
