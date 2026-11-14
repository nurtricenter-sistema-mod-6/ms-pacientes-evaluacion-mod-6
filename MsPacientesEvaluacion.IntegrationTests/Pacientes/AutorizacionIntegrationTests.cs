using System.Net;
using System.Net.Http.Json;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// S7 (S3) y S4: cada endpoint declara sus roles (matriz D8 del plan) y, con rol paciente,
// el recurso tiene que ser suyo según el claim paciente_id.
[Collection(ApiCollection.Nombre)]
public class AutorizacionIntegrationTests
{
    private readonly PacientesApiFactory _factory;
    private readonly HttpClient _admin;

    public AutorizacionIntegrationTests(PacientesApiFactory factory)
    {
        _factory = factory;
        _admin = factory.ClienteCon("admin");
    }

    [Fact]
    public async Task ListarPacientes_SinToken_Retorna401NoAutenticado()
    {
        // Arrange
        var anonimo = _factory.CreateClient();

        // Act
        var response = await anonimo.GetAsync("/api/pacientes");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("NO_AUTENTICADO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task ListarPacientes_ConTokenDeVariosRoles_Retorna403AunqueUnoSeaAdmin()
    {
        // Arrange: S8 (REGLAS-MINIMAS, L50 #17), un token con más de un rol no tiene ninguno.
        var cliente = _factory.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", TokenDePrueba.Generar(new[] { "paciente", "admin" }));

        // Act
        var response = await cliente.GetAsync("/api/pacientes");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("ACCESO_DENEGADO", "No tiene permiso para realizar esta operación."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task Health_SinToken_Retorna200()
    {
        // Act: S8, /health es el único endpoint anónimo (lo consulta Consul).
        var response = await _factory.CreateClient().GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ListarPacientes_ConRolCocina_Retorna403AccesoDenegado()
    {
        // Act
        var response = await _factory.ClienteCon("cocina").GetAsync("/api/pacientes");

        // Assert: S27 (D2.1), el mismo mensaje del catálogo común en todos los servicios.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("ACCESO_DENEGADO", "No tiene permiso para realizar esta operación."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task ListarPacientes_ConRolPaciente_Retorna403()
    {
        // Act
        var response = await _factory.ClienteCon("paciente", Guid.NewGuid().ToString()).GetAsync("/api/pacientes");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RegistrarPaciente_ConRolNutricionista_Retorna201()
    {
        // Act
        var response = await _factory.ClienteCon("nutricionista").PostAsJsonAsync("/api/pacientes", ApiHelpers.NuevoPaciente());

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RegistrarPaciente_ConRolPaciente_Retorna403()
    {
        // Act
        var response = await _factory.ClienteCon("paciente", Guid.NewGuid().ToString())
            .PostAsJsonAsync("/api/pacientes", ApiHelpers.NuevoPaciente());

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RegistrarConsultaInicial_ConRolNutricionista_Retorna204()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("nutricionista")
            .PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task RegistrarConsultaInicial_PacientePropio_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("paciente", pacienteId.ToString())
            .PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RegistrarEvaluacion_ConRolNutricionista_Retorna204()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial()); // T29

        // Act
        var response = await _factory.ClienteCon("nutricionista")
            .PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-05", 79m));

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task AsignarNutricionista_ConRolNutricionista_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("nutricionista")
            .PostAsJsonAsync($"/api/pacientes/{pacienteId}/asignar-nutricionista", new { nutricionistaId = Guid.NewGuid() });

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AsignarNutricionista_ConRolAdmin_Retorna204()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync(
            $"/api/pacientes/{pacienteId}/asignar-nutricionista", new { nutricionistaId = Guid.NewGuid() });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DesactivarPaciente_ConRolNutricionista_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("nutricionista").PostAsync($"/api/pacientes/{pacienteId}/desactivar", null);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task EventosRecibidos_ConRolNutricionista_Retorna403()
    {
        // Act
        var response = await _factory.ClienteCon("nutricionista").GetAsync("/api/integracion/eventos-recibidos");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task EventosRecibidos_ConRolAdmin_Retorna200()
    {
        // Act
        var response = await _admin.GetAsync("/api/integracion/eventos-recibidos");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ObtenerPorId_ConRolNutricionista_Retorna200()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("nutricionista").GetAsync($"/api/pacientes/{pacienteId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ObtenerPorId_PacientePropio_Retorna200()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("paciente", pacienteId.ToString()).GetAsync($"/api/pacientes/{pacienteId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ObtenerPorId_DeOtroPaciente_Retorna403AccesoDenegado()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var otroPacienteId = await ApiHelpers.CrearPacienteAsync(_admin, "Otro", "Paciente");

        // Act
        var response = await _factory.ClienteCon("paciente", otroPacienteId.ToString()).GetAsync($"/api/pacientes/{pacienteId}");

        // Assert: un recurso ajeno es el mismo caso que un rol insuficiente (S26 #17, S27).
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(("ACCESO_DENEGADO", "No tiene permiso para realizar esta operación."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task ObtenerPorId_PacienteSinClaimPacienteId_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("paciente").GetAsync($"/api/pacientes/{pacienteId}");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ObtenerPorId_PacienteConClaimMalformado_Retorna403()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _factory.ClienteCon("paciente", "no-es-un-guid").GetAsync($"/api/pacientes/{pacienteId}");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
