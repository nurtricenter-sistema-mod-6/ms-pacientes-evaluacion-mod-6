using System.Net;
using System.Net.Http.Json;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// S8 (H2): /health comprueba la base y el broker; Consul lo consulta sin token.
[Collection(ApiCollection.Nombre)]
public class SaludConBaseIntegrationTests
{
    private readonly PacientesApiFactory _factory;

    public SaludConBaseIntegrationTests(PacientesApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_ConBaseDisponibleYSinToken_Retorna200Healthy()
    {
        // Act
        var response = await _factory.CreateClient().GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SaludDto>(ApiHelpers.JsonOptions);
        Assert.Equal("Healthy", body!.Estado);
        Assert.Contains(body.Componentes, c => c.Nombre == "base-de-datos" && c.Estado == "Healthy");
        Assert.Contains(body.Componentes, c => c.Nombre == "rabbitmq" && c.Estado == "Healthy");
    }
}

public class SaludSinBaseIntegrationTests : IClassFixture<PacientesApiSinBaseFactory>
{
    private readonly PacientesApiSinBaseFactory _factory;

    public SaludSinBaseIntegrationTests(PacientesApiSinBaseFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_ConBaseInalcanzable_Retorna503Unhealthy()
    {
        // Act
        var response = await _factory.CreateClient().GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SaludDto>(ApiHelpers.JsonOptions);
        Assert.Equal("Unhealthy", body!.Estado);
        Assert.Contains(body.Componentes, c => c.Nombre == "base-de-datos" && c.Estado == "Unhealthy");
    }

    [Fact]
    public async Task ListarPacientes_ConBaseInalcanzable_Retorna503ServicioNoDisponible()
    {
        // Arrange
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("admin"));

        // Act
        var response = await client.GetAsync("/api/pacientes");

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("SERVICIO_NO_DISPONIBLE", await ApiHelpers.LeerCodigoAsync(response));
    }
}

public sealed record SaludDto(string Estado, List<ComponenteSaludDto> Componentes);

public sealed record ComponenteSaludDto(string Nombre, string Estado, string? Descripcion);
