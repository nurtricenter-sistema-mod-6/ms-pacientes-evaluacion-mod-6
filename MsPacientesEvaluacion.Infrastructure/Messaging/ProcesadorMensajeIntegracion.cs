using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Infrastructure.Inbox;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.Infrastructure.Messaging;

public enum ResultadoProceso
{
    Procesado,
    Duplicado,
    SinManejador,
}

/// <summary>
/// Inbox de un mensaje de integración (M5, M6), separado del transporte para probarlo contra
/// la base real: si el MessageId ya está en EventosProcesados se ignora; si no, el manejador
/// lo procesa y la fila del inbox se guarda en el mismo SaveChanges. Las excepciones suben al
/// consumidor, que decide ack, DLQ o un reintento (M3).
/// </summary>
public sealed class ProcesadorMensajeIntegracion
{
    private readonly PacientesDbContext _context;
    private readonly IEnumerable<IManejadorEventoIntegracion> _manejadores;
    private readonly TimeProvider _reloj;

    public ProcesadorMensajeIntegracion(PacientesDbContext context, IEnumerable<IManejadorEventoIntegracion> manejadores, TimeProvider reloj)
    {
        _context = context;
        _manejadores = manejadores;
        _reloj = reloj;
    }

    public async Task<ResultadoProceso> ProcesarAsync(string routingKey, string messageId, string json, CancellationToken cancellationToken)
    {
        if (await _context.EventosProcesados.AnyAsync(e => e.MessageId == messageId, cancellationToken))
            return ResultadoProceso.Duplicado;

        var manejador = _manejadores.FirstOrDefault(m => m.RoutingKey == routingKey);
        if (manejador is null)
            return ResultadoProceso.SinManejador;

        // M3: un payload que no es JSON viola el contrato (JsonException ⇒ DLQ) y nunca llega
        // al inbox, donde rompería GET /api/integracion/eventos-recibidos.
        using (JsonDocument.Parse(json)) { }

        await manejador.ManejarAsync(json, cancellationToken);

        _context.EventosProcesados.Add(new EventoProcesado
        {
            MessageId = messageId,
            RoutingKey = routingKey,
            Payload = json,
            RecibidoEn = _reloj.GetUtcNow().UtcDateTime,
        });
        await _context.SaveChangesAsync(cancellationToken);
        return ResultadoProceso.Procesado;
    }
}
