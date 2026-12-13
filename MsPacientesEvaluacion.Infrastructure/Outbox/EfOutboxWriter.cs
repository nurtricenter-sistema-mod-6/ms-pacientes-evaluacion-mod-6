using System.Text.Json;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Infrastructure.Correlacion;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.Infrastructure.Outbox;

/// <summary>
/// Encola el evento de integración en el change tracker del mismo PacientesDbContext
/// que usa el handler (son el mismo scope). No llama SaveChanges: el mensaje queda
/// pendiente hasta que el handler confirme la transacción completa (aggregate + outbox)
/// con _unitOfWork.GuardarCambios().
/// </summary>
public sealed class EfOutboxWriter : IIntegrationEventOutbox
{
    private readonly PacientesDbContext _context;
    private readonly TimeProvider _reloj;

    public EfOutboxWriter(PacientesDbContext context, TimeProvider reloj)
    {
        _context = context;
        _reloj = reloj;
    }

    public void Enqueuear(string routingKey, object integrationEvent)
    {
        var mensaje = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Tipo = integrationEvent.GetType().Name,
            RoutingKey = routingKey,
            Payload = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), JsonEventos.Opciones),
            OcurridoEn = _reloj.GetUtcNow().UtcDateTime, // D7: instante del reloj inyectado, en UTC
            ProcesadoEn = null,
            // H3: el id del flujo en curso; sin contexto (p. ej. un proceso sin petición), uno nuevo.
            CorrelationId = ContextoDeCorrelacion.Actual ?? ContextoDeCorrelacion.Nuevo(),
        };

        _context.OutboxMessages.Add(mensaje);
    }
}
