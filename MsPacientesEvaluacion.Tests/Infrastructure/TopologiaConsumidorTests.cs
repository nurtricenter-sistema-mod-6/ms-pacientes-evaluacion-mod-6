using Moq;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using RabbitMQ.Client;

namespace MsPacientesEvaluacion.Tests.Infrastructure;

// R-4: la cola es durable y sus bindings sobreviven a un despliegue. Las routing keys que el servicio
// dejó de consumir se desenlazan al arrancar; si no, sus mensajes llegarían sin manejador y caerían a la DLQ.
public class TopologiaConsumidorTests
{
    private const string Cola = "ms-pacientes.eventos";
    private const string Exchange = "nurtricenter.events";

    [Fact]
    public void Enlazar_DesenlazaLasRoutingKeysRetiradas()
    {
        // Arrange
        var canal = new Mock<IModel>();

        // Act
        ConsumidorEventosIntegracion.Enlazar(canal.Object, Cola, Exchange, new[] { "entrega.confirmada" });

        // Assert
        foreach (var retirada in ConsumidorEventosIntegracion.RoutingKeysRetiradas)
            canal.Verify(c => c.QueueUnbind(Cola, Exchange, retirada, It.IsAny<IDictionary<string, object>>()), Times.Once);
        canal.Verify(c => c.QueueBind(Cola, Exchange, "entrega.confirmada", It.IsAny<IDictionary<string, object>>()), Times.Once);
    }

    [Fact]
    public void Enlazar_NoDesenlazaUnaRoutingKeyQueVuelveATenerManejador()
    {
        // Arrange
        var canal = new Mock<IModel>();

        // Act
        ConsumidorEventosIntegracion.Enlazar(canal.Object, Cola, Exchange, new[] { "servicio.contratado" });

        // Assert
        canal.Verify(c => c.QueueUnbind(Cola, Exchange, "servicio.contratado", It.IsAny<IDictionary<string, object>>()), Times.Never);
        canal.Verify(c => c.QueueBind(Cola, Exchange, "servicio.contratado", It.IsAny<IDictionary<string, object>>()), Times.Once);
    }
}
