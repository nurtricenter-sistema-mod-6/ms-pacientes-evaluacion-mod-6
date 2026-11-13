using System.ComponentModel;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Domain.Errores;
using RabbitMQ.Client.Exceptions;

namespace MsPacientesEvaluacion.Api.Middleware;

// S19 (D2): el único punto donde una excepción se vuelve un error HTTP. Ninguna entrada del
// cliente produce un 500 y todo error responde {codigo, mensaje}.
// - DomainException: su TipoError decide el estado (Validacion 400, Conflicto 409, NoEncontrado 404).
// - DbUpdateConcurrencyException, índice único o FK: 409 CONFLICTO_DE_DATOS.
// - Texto o número fuera de la columna: 400 DATO_FUERA_DE_RANGO.
// - Base o broker inalcanzable: 503 SERVICIO_NO_DISPONIBLE, el cliente puede reintentar.
// - Cualquier otra: 500 ERROR_INTERNO con mensaje fijo (nunca ex.Message), solo para un bug real.
public sealed class ExceptionHandlingMiddleware
{
    // Números de SqlException: violación de índice único (2601, 2627), FK (547),
    // truncamiento (2628, 8152) y desbordamiento aritmético (8115, 220).
    private static readonly int[] Duplicados = { 2601, 2627, 547 };
    private static readonly int[] FueraDeRango = { 2628, 8152, 8115, 220 };

    // Errores de conexión o de disponibilidad del servidor (tiempo de espera, red, login, base inaccesible).
    private static readonly int[] SinConexion = { -2, -1, 2, 53, 64, 233, 4060, 10053, 10054, 10060, 10061, 11001, 18456, 40613 };

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning("DomainException {Codigo}: {Mensaje}", ex.Codigo, ex.Message);
            await EscribirAsync(context, MapearHttpStatus(ex.Tipo), ex.Codigo, ex.Message);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Conflicto de concurrencia en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirConflictoAsync(context);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && Duplicados.Contains(sql.Number))
        {
            _logger.LogWarning(ex, "Conflicto de datos (SQL {Numero})", sql.Number);
            await EscribirConflictoAsync(context);
        }
        catch (DbUpdateException ex) when (EsFueraDeRango(ex.InnerException))
        {
            _logger.LogWarning(ex, "Dato fuera de rango al guardar");
            await EscribirAsync(context, StatusCodes.Status400BadRequest, "DATO_FUERA_DE_RANGO",
                "Un valor de la solicitud excede la longitud o el rango permitido.");
        }
        catch (Exception ex) when (EsServicioNoDisponible(ex))
        {
            _logger.LogError(ex, "Base de datos o broker no disponible en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, StatusCodes.Status503ServiceUnavailable, "SERVICIO_NO_DISPONIBLE",
                "El servicio no está disponible en este momento. Intente nuevamente en unos segundos.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerró la conexión: no hay a quién responder.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción no controlada en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, StatusCodes.Status500InternalServerError, "ERROR_INTERNO",
                "Error interno del servidor. Intente nuevamente o contacte al administrador.");
        }
    }

    // El servidor rechaza el valor (truncamiento, desbordamiento) o SqlClient no puede
    // convertir el parámetro a la precisión de la columna (decimal(8,2) con 99999999).
    private static bool EsFueraDeRango(Exception? inner) => inner switch
    {
        SqlException sql => FueraDeRango.Contains(sql.Number),
        ArgumentException arg => arg.Message.Contains("out of range", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private static bool EsServicioNoDisponible(Exception ex) => ex switch
    {
        SqlException sql => sql.Class >= 20 || SinConexion.Contains(sql.Number) || sql.InnerException is Win32Exception or SocketException,
        BrokerUnreachableException or TimeoutException => true,
        { InnerException: { } inner } => EsServicioNoDisponible(inner),
        _ => false,
    };

    private static int MapearHttpStatus(TipoError tipo) => tipo switch
    {
        TipoError.Conflicto => StatusCodes.Status409Conflict,
        TipoError.NoEncontrado => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status400BadRequest,
    };

    private static Task EscribirConflictoAsync(HttpContext context) =>
        EscribirAsync(context, StatusCodes.Status409Conflict, "CONFLICTO_DE_DATOS", "La operación entra en conflicto con datos existentes.");

    private static async Task EscribirAsync(HttpContext context, int status, string codigo, string mensaje)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.Clear();
        await RespuestasDeError.EscribirAsync(context.Response, status, codigo, mensaje);
    }
}
