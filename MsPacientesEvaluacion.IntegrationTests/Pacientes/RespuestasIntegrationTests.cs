using System.Net;
using System.Net.Http.Json;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// A5 (REGLAS-MINIMAS, S27): todo éxito es 200 con cuerpo JSON. Una creación o un comando
// devuelven el recurso exactamente como lo devuelve su GET.
[Collection(ApiCollection.Nombre)]
public class RespuestasIntegrationTests
{
    private readonly HttpClient _admin;

    public RespuestasIntegrationTests(PacientesApiFactory factory)
    {
        _admin = factory.ClienteCon("admin");
    }

    private async Task AssertDevuelveElPacienteComoSuGetAsync(HttpResponseMessage response, Guid pacienteId)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(await _admin.GetStringAsync($"/api/pacientes/{pacienteId}"), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RegistrarPaciente_Devuelve200ConElPacienteComoSuGet()
    {
        // Act
        var response = await _admin.PostAsJsonAsync("/api/pacientes", ApiHelpers.NuevoPaciente());

        // Assert
        var id = (await response.Content.ReadFromJsonAsync<ApiHelpers.IdCreado>(ApiHelpers.JsonOptions))!.Id;
        await AssertDevuelveElPacienteComoSuGetAsync(response, id);
    }

    [Fact]
    public async Task RegistrarConsultaInicial_Devuelve200ConElPacienteComoSuGet()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Assert
        await AssertDevuelveElPacienteComoSuGetAsync(response, pacienteId);
    }

    [Fact]
    public async Task RegistrarEvaluacion_Devuelve200ConElPacienteComoSuGet()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-10", 79m));

        // Assert
        await AssertDevuelveElPacienteComoSuGetAsync(response, pacienteId);
    }

    [Fact]
    public async Task AsignarNutricionista_Devuelve200ConElPacienteComoSuGet()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/asignar-nutricionista", new { nutricionistaId = Guid.NewGuid() });

        // Assert
        await AssertDevuelveElPacienteComoSuGetAsync(response, pacienteId);
    }

    [Fact]
    public async Task DesactivarPaciente_Devuelve200ConElPacienteComoSuGet()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsync($"/api/pacientes/{pacienteId}/desactivar", null);

        // Assert
        await AssertDevuelveElPacienteComoSuGetAsync(response, pacienteId);
    }
}
