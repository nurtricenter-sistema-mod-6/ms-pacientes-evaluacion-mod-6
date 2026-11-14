using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsPacientesEvaluacion.Api.Middleware;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// S27 (REGLAS-MINIMAS D2.1): los casos genéricos que el cliente no puede provocar por HTTP
// en el TestServer (límite de Kestrel, carrera de concurrencia, base caída) se prueban sobre
// el middleware: mismo código y mismo mensaje del catálogo común que en los demás servicios.
[Trait("Capa", "Unit")]
public sealed class MiddlewareDeErroresTests
{
    private static async Task<(int Status, string Codigo, string Mensaje)> EjecutarAsync(Exception excepcion)
    {
        var contexto = new DefaultHttpContext();
        contexto.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => throw excepcion, NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(contexto);

        contexto.Response.Body.Position = 0;
        var cuerpo = await JsonSerializer.DeserializeAsync<JsonElement>(contexto.Response.Body);
        return (contexto.Response.StatusCode, cuerpo.GetProperty("codigo").GetString()!, cuerpo.GetProperty("mensaje").GetString()!);
    }

    [Fact]
    public async Task CuerpoDemasiadoGrande_Devuelve413()
    {
        var resultado = await EjecutarAsync(new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge));

        Assert.Equal((413, "SOLICITUD_DEMASIADO_GRANDE", "La solicitud supera el tamaño máximo permitido."), resultado);
    }

    [Fact]
    public async Task LimiteDeFormularioExcedido_Devuelve413()
    {
        var resultado = await EjecutarAsync(new InvalidDataException("Multipart body length limit 16384 exceeded."));

        Assert.Equal((413, "SOLICITUD_DEMASIADO_GRANDE", "La solicitud supera el tamaño máximo permitido."), resultado);
    }

    [Fact]
    public async Task SolicitudHttpIlegible_Devuelve400SolicitudInvalida()
    {
        var resultado = await EjecutarAsync(new BadHttpRequestException("Unexpected end of request content."));

        Assert.Equal((400, "SOLICITUD_INVALIDA", "La solicitud no es válida."), resultado);
    }

    [Fact]
    public async Task ConflictoDeConcurrencia_Devuelve409ConflictoDeConcurrencia()
    {
        var resultado = await EjecutarAsync(new DbUpdateConcurrencyException("la fila cambió"));

        Assert.Equal((409, "CONFLICTO_DE_CONCURRENCIA", "El recurso fue modificado por otra operación. Consúltelo de nuevo e intente otra vez."), resultado);
    }

    [Fact]
    public async Task ArgumentException_Devuelve400ValorInvalidoSinElTextoDeLaExcepcion()
    {
        var resultado = await EjecutarAsync(new ArgumentException("Value cannot be empty. (Parameter 'id')"));

        Assert.Equal((400, "VALOR_INVALIDO", "Un valor de la solicitud no es válido."), resultado);
    }

    [Fact]
    public async Task FormatException_Devuelve400ValorInvalido()
    {
        var resultado = await EjecutarAsync(new FormatException("Input string was not in a correct format."));

        Assert.Equal((400, "VALOR_INVALIDO", "Un valor de la solicitud no es válido."), resultado);
    }

    [Fact]
    public async Task BaseNoDisponible_Devuelve503()
    {
        var resultado = await EjecutarAsync(new TimeoutException());

        Assert.Equal((503, "SERVICIO_NO_DISPONIBLE", "El servicio no está disponible en este momento. Intente nuevamente en unos segundos."), resultado);
    }

    [Fact]
    public async Task FalloInesperado_Devuelve500ConElMensajeFijo()
    {
        var resultado = await EjecutarAsync(new InvalidOperationException("detalle interno"));

        Assert.Equal((500, "ERROR_INTERNO", "Ocurrió un error interno. Intente nuevamente o contacte al administrador."), resultado);
    }
}
