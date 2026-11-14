using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MsPacientesEvaluacion.Api.Seguridad;
using MsPacientesEvaluacion.Application.Interfaces;

namespace MsPacientesEvaluacion.Api.Controllers;

/// <summary>
/// Endpoint de apoyo para la demo/defensa: permite verificar, vía HTTP, los últimos
/// eventos de integración recibidos por RabbitMQ (se leen del inbox EventosProcesados)
/// sin depender únicamente de los logs. Solo lectura: no es un canal de integración.
/// </summary>
[ApiController]
[Route("api/integracion")]
[Authorize(Roles = Roles.Admin)]
public class IntegracionController : ControllerBase
{
    private const int CantidadMaxima = 200;

    private readonly IReceivedIntegrationEventsStore _store;

    public IntegracionController(IReceivedIntegrationEventsStore store)
    {
        _store = store;
    }

    [HttpGet("eventos-recibidos")]
    public async Task<IActionResult> ObtenerEventosRecibidos([FromQuery] int cantidad = 20, CancellationToken cancellationToken = default)
    {
        // S19: una cantidad fuera de rango es un error de entrada (400), no un fallo de la base.
        if (cantidad is < 1 or > CantidadMaxima)
            return BadRequest(new { codigo = "CANTIDAD_DE_EVENTOS_INVALIDA", mensaje = $"La cantidad de eventos debe estar entre 1 y {CantidadMaxima}." });

        var eventos = await _store.ObtenerUltimosAsync(cantidad, cancellationToken);
        return Ok(eventos);
    }
}
