using System.Text.Json;
using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Infrastructure.Messaging;

namespace MsPacientesEvaluacion.Tests.Infrastructure;

// M3 (REGLAS-MINIMAS): what the consumer does with a delivery whose processing failed.
public class PoliticaDeFallosM3Tests
{
    [Fact]
    public void PayloadQueIncumpleElContrato_VaDirectoALaDlq() =>
        Assert.Equal(DecisionFallo.AlDeadLetter,
            ConsumidorEventosIntegracion.Clasificar(new JsonException("ilegible"), redelivered: false));

    [Fact]
    public void ReglaDeNegocioRechazada_VaDirectoALaDlq() =>
        Assert.Equal(DecisionFallo.AlDeadLetter,
            ConsumidorEventosIntegracion.Clasificar(
                new DomainException("PACIENTE_NO_ENCONTRADO", "No existe.", TipoError.NoEncontrado), redelivered: false));

    [Fact]
    public void FalloTransitorioEnLaPrimeraEntrega_SeReintenta() =>
        Assert.Equal(DecisionFallo.Reintentar,
            ConsumidorEventosIntegracion.Clasificar(new TimeoutException("la base no respondió"), redelivered: false));

    [Fact]
    public void FalloTransitorioEnUnaReentrega_VaALaDlq() =>
        Assert.Equal(DecisionFallo.AlDeadLetter,
            ConsumidorEventosIntegracion.Clasificar(new TimeoutException("la base no respondió"), redelivered: true));
}
