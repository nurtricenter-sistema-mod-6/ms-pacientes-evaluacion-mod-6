using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.ReadModels;

namespace MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;

/// <summary>entrega.confirmada (ms-logistica): la parada queda ENTREGADA con su constancia en el historial del paciente.</summary>
public sealed class EntregaConfirmadaManejador : IManejadorEventoIntegracion
{
    private readonly IHistorialEntregasStore _store;

    public EntregaConfirmadaManejador(IHistorialEntregasStore store)
    {
        _store = store;
    }

    public string RoutingKey => "entrega.confirmada";

    public Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var payload = PayloadEvento.Leer(payloadJson);
        var constancia = payload.Objeto("constancia");

        var hecho = EntregaPaciente.Entrega(
            payload.Id("paradaId"),
            payload.Id("rutaId"),
            payload.Id("paqueteId"),
            payload.Id("pacienteId"),
            constancia.Instante("fechaHora"),
            constancia.Enumerado("tipo", EntregaPaciente.LongitudMaximaEnum),
            constancia.Texto("receptorNombre"),
            constancia.Texto("urlEvidencia"));

        return HistorialEntregas.RegistrarAsync(_store, hecho, cancellationToken);
    }
}
