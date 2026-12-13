using System.Net;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// H3: toda respuesta HTTP, también los errores, devuelve el X-Correlation-Id efectivo:
// el recibido si es válido, uno nuevo si falta o no cumple ^[A-Za-z0-9._-]{1,64}$.
[Collection(ApiCollection.Nombre)]
public sealed class CorrelacionHttpIntegrationTests
{
    private const string Cabecera = "X-Correlation-Id";

    private readonly PacientesApiFactory _factory;

    public CorrelacionHttpIntegrationTests(PacientesApiFactory factory) => _factory = factory;

    private static HttpRequestMessage Listado(string? correlationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/pacientes");
        if (correlationId is not null)
            request.Headers.TryAddWithoutValidation(Cabecera, correlationId);
        return request;
    }

    private static string? Leer(HttpResponseMessage response) =>
        response.Headers.TryGetValues(Cabecera, out var valores) ? valores.Single() : null;

    [Fact]
    public async Task ConIdValido_LaRespuestaLoDevuelve()
    {
        // Arrange
        var admin = _factory.ClienteCon("admin");

        // Act
        var response = await admin.SendAsync(Listado("corr-valido_1.a"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("corr-valido_1.a", Leer(response));
    }

    [Fact]
    public async Task SinId_LaRespuestaTraeUnoNuevo()
    {
        // Arrange
        var admin = _factory.ClienteCon("admin");

        // Act
        var response = await admin.SendAsync(Listado(null));

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", Leer(response));
    }

    [Theory]
    [InlineData("con espacios")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]
    public async Task ConIdInvalido_SeReemplazaPorUnoNuevo(string invalido)
    {
        // Arrange
        var admin = _factory.ClienteCon("admin");

        // Act
        var response = await admin.SendAsync(Listado(invalido));

        // Assert: nunca se rechaza la petición por el id.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches("^[0-9a-f]{32}$", Leer(response));
    }

    [Fact]
    public async Task RespuestaDeError401_TambienLoDevuelve()
    {
        // Arrange: sin token.
        var anonimo = _factory.CreateClient();

        // Act
        var response = await anonimo.SendAsync(Listado("corr-401"));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("corr-401", Leer(response));
    }

    [Fact]
    public async Task RespuestaDeError404_TambienLoDevuelve()
    {
        // Arrange
        var admin = _factory.ClienteCon("admin");
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/no-existe");
        request.Headers.Add(Cabecera, "corr-404");

        // Act
        var response = await admin.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("corr-404", Leer(response));
    }
}
