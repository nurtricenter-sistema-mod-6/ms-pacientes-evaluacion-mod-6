using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.ReadModels;

namespace MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;

/// <summary>incidencia_entrega.registrada (ms-logistica): la parada queda con su incidencia en el historial del paciente.</summary>
public sealed class IncidenciaEntregaRegistradaManejador : IManejadorEventoIntegracion
{
    private readonly IHistorialEntregasStore _store;

    public IncidenciaEntregaRegistradaManejador(IHistorialEntregasStore store)
    {
        _store = store;
    }

    public string RoutingKey => "incidencia_entrega.registrada";

    public Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var payload = PayloadEvento.Leer(payloadJson);

        var hecho = EntregaPaciente.Incidencia(
            payload.Id("paradaId"),
            payload.Id("rutaId"),
            payload.Id("paqueteId"),
            payload.Id("pacienteId"),
            payload.Instante("fechaHora"),
            payload.Enumerado("motivo", EntregaPaciente.LongitudMaximaEnum),
            payload.TextoOpcional("descripcion") ?? string.Empty,
            payload.TextoOpcional("urlFoto"));

        return HistorialEntregas.RegistrarAsync(_store, hecho, cancellationToken);
    }
}
