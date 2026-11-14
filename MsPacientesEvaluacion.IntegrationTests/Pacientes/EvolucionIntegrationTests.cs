using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// S14: GET /api/pacientes/{id}/evolucion — consulta inicial y evaluaciones ordenadas por
// fecha con su tendencia; roles admin, nutricionista y paciente (solo la propia, S4).
[Collection(ApiCollection.Nombre)]
public class EvolucionIntegrationTests
{
    private readonly PacientesApiFactory _factory;
    private readonly HttpClient _admin;

    public EvolucionIntegrationTests(PacientesApiFactory factory)
    {
        _factory = factory;
        _admin = factory.ClienteCon("admin");
    }

    private async Task<Guid> PacienteConSeguimientoAsync()
    {
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial("2026-11-02", 82m, 1.75m));
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-20", 81m, "Media"));
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-06", 80m));
        return pacienteId;
    }

    [Fact]
    public async Task Evolucion_PacientePropio_Retorna200ConConsultaYEvaluacionesOrdenadasConTendencia()
    {
        // Arrange
        var pacienteId = await PacienteConSeguimientoAsync();

        // Act
        var response = await _factory.ClienteCon("paciente", pacienteId.ToString()).GetAsync($"/api/pacientes/{pacienteId}/evolucion");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(pacienteId, body.GetProperty("pacienteId").GetGuid());

        var consulta = body.GetProperty("consultaInicial");
        Assert.Equal("2026-11-02", consulta.GetProperty("fecha").GetString());
        Assert.Equal(82m, consulta.GetProperty("peso").GetDecimal());
        Assert.Equal(1.75m, consulta.GetProperty("altura").GetDecimal());

        var evaluaciones = body.GetProperty("evaluaciones").EnumerateArray().ToList();
        Assert.Equal(new[] { "2026-11-06", "2026-11-20" }, evaluaciones.Select(e => e.GetProperty("fecha").GetString()));
        Assert.Equal(JsonValueKind.Null, evaluaciones[0].GetProperty("tendencia").ValueKind);
        Assert.Equal("RETROCESO", evaluaciones[1].GetProperty("tendencia").GetString());

        var segunda = evaluaciones[1];
        Assert.Equal(81m, segunda.GetProperty("peso").GetDecimal());
        Assert.Equal(90m, segunda.GetProperty("medidas").GetProperty("cintura").GetDecimal());
        Assert.Equal(100m, segunda.GetProperty("medidas").GetProperty("cadera").GetDecimal());
        Assert.Equal(26.1m, segunda.GetProperty("medidas").GetProperty("imc").GetDecimal());
        Assert.Equal("Media", segunda.GetProperty("adherencia").GetString());
        Assert.Equal("Control", segunda.GetProperty("observaciones").GetString());
    }

    [Fact]
    public async Task Evolucion_DeOtroPaciente_Retorna403()
    {
        // Arrange
        var pacienteId = await PacienteConSeguimientoAsync();

        // Act
        var response = await _factory.ClienteCon("paciente", Guid.NewGuid().ToString()).GetAsync($"/api/pacientes/{pacienteId}/evolucion");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ACCESO_DENEGADO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task Evolucion_ConRolNutricionista_Retorna200()
    {
        // Arrange
        var pacienteId = await PacienteConSeguimientoAsync();

        // Act
        var response = await _factory.ClienteCon("nutricionista").GetAsync($"/api/pacientes/{pacienteId}/evolucion");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Evolucion_ConRolCocina_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("cocina").GetAsync($"/api/pacientes/{pacienteId}/evolucion");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Evolucion_PacienteSinConsultaNiEvaluaciones_Retorna200ConListaVacia()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var body = JsonDocument.Parse(await _admin.GetStringAsync($"/api/pacientes/{pacienteId}/evolucion")).RootElement;

        // Assert
        Assert.Equal(JsonValueKind.Null, body.GetProperty("consultaInicial").ValueKind);
        Assert.Empty(body.GetProperty("evaluaciones").EnumerateArray());
    }

    [Fact]
    public async Task Evolucion_PacienteInexistente_Retorna400PacienteNoEncontrado()
    {
        // Act
        var response = await _admin.GetAsync($"/api/pacientes/{Guid.NewGuid()}/evolucion");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("PACIENTE_NO_ENCONTRADO", await ApiHelpers.LeerCodigoAsync(response));
    }
}
