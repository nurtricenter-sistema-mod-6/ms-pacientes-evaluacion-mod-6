using System.ComponentModel;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Domain.Errores;
using RabbitMQ.Client.Exceptions;

namespace MsPacientesEvaluacion.Api.Middleware;

// S19 (D2): el único punto donde una excepción se vuelve un error HTTP. Ninguna entrada del
// cliente produce un 500 y todo error responde {codigo, mensaje}.
// Los casos genéricos usan el catálogo común (S27, REGLAS-MINIMAS §2.2 D2.1).
// - DomainException: su TipoError decide el estado (Validacion 400, Conflicto 409, NoEncontrado 400:
//   S27, el 404 queda solo para un path inexistente).
// - Cuerpo demasiado grande (Kestrel o límite de formulario): 413.
// - ArgumentException o FormatException: 400 VALOR_INVALIDO, sin el texto de la excepción.
// - DbUpdateConcurrencyException: 409 CONFLICTO_DE_CONCURRENCIA; índice único o FK: 409 CONFLICTO_DE_DATOS.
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
        catch (Exception ex) when (EsCuerpoDemasiadoGrande(ex))
        {
            _logger.LogWarning(ex, "Cuerpo demasiado grande en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, ErroresGenericos.SolicitudDemasiadoGrande);
        }
        catch (BadHttpRequestException ex)
        {
            // Cuerpo ilegible a nivel HTTP (fin inesperado, cabeceras inválidas).
            _logger.LogWarning(ex, "Solicitud HTTP inválida en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, ErroresGenericos.SolicitudInvalida);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            _logger.LogWarning(ex, "Valor inválido en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, ErroresGenericos.ValorInvalido);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Conflicto de concurrencia en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, ErroresGenericos.ConflictoDeConcurrencia);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && Duplicados.Contains(sql.Number))
        {
            _logger.LogWarning(ex, "Conflicto de datos (SQL {Numero})", sql.Number);
            await EscribirAsync(context, ErroresGenericos.ConflictoDeDatos);
        }
        catch (DbUpdateException ex) when (EsFueraDeRango(ex.InnerException))
        {
            _logger.LogWarning(ex, "Dato fuera de rango al guardar");
            await EscribirAsync(context, ErroresGenericos.DatoFueraDeRango);
        }
        catch (Exception ex) when (EsServicioNoDisponible(ex))
        {
            _logger.LogError(ex, "Base de datos o broker no disponible en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, ErroresGenericos.ServicioNoDisponible);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerró la conexión: no hay a quién responder.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción no controlada en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, ErroresGenericos.ErrorInterno);
        }
    }

    // Kestrel lanza BadHttpRequestException(413) al pasar MaxRequestBodySize; el lector
    // de formularios lanza InvalidDataException al pasar sus límites (multipart).
    private static bool EsCuerpoDemasiadoGrande(Exception ex) => ex switch
    {
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => true,
        InvalidDataException => true,
        _ => false,
    };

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
        TipoError.NoEncontrado => StatusCodes.Status400BadRequest, // S27: el 404 es solo para un path inexistente
        _ => StatusCodes.Status400BadRequest,
    };

    private static Task EscribirAsync(HttpContext context, ErrorGenerico error) =>
        EscribirAsync(context, error.Status, error.Codigo, error.Mensaje);

    private static async Task EscribirAsync(HttpContext context, int status, string codigo, string mensaje)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.Clear();
        await RespuestasDeError.EscribirAsync(context.Response, status, codigo, mensaje);
    }
}
