using System.Net;
using System.Net.Http.Json;
using System.Text;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// S19 (D2): ninguna entrada realista del cliente produce un 500 y todo error responde
// {codigo, mensaje}: 400 validación, 409 conflicto de estado o de datos, 404 inexistente.
[Collection(ApiCollection.Nombre)]
public class ErroresIntegrationTests
{
    private readonly HttpClient _admin;

    public ErroresIntegrationTests(PacientesApiFactory factory)
    {
        _admin = factory.ClienteCon("admin");
    }

    private static StringContent Json(string cuerpo) => new(cuerpo, Encoding.UTF8, "application/json");

    [Fact]
    public async Task ObtenerPorId_ConGuidMalformado_Retorna400IdInvalido()
    {
        // Act
        var response = await _admin.GetAsync("/api/pacientes/no-es-un-guid");

        // Assert: S27 (D2.1), un id mal formado en la ruta es ID_INVALIDO con el nombre del parámetro.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("ID_INVALIDO", "El identificador 'id' no tiene un formato válido."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task ObtenerPorId_ConGuidVacio_Retorna400IdInvalido()
    {
        // Act
        var response = await _admin.GetAsync($"/api/pacientes/{Guid.Empty}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("ID_INVALIDO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task ObtenerPorId_PacienteInexistente_Retorna400PacienteNoEncontrado()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        var response = await _admin.GetAsync($"/api/pacientes/{id}");

        // Assert: S27, el 404 queda solo para un path que no existe.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("PACIENTE_NO_ENCONTRADO", $"No existe el paciente '{id}'."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task PathInexistente_Retorna404RecursoNoEncontrado()
    {
        // Act
        var response = await _admin.GetAsync("/api/no-existe");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(("RECURSO_NO_ENCONTRADO", "El recurso solicitado no existe."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_ConJsonMalformado_Retorna400SolicitudInvalida()
    {
        // Act
        var response = await _admin.PostAsync("/api/pacientes", Json("{ \"nombre\": \"Ana\", "));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SOLICITUD_INVALIDA", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_SinCamposObligatorios_Retorna400SolicitudInvalida()
    {
        // Act
        var response = await _admin.PostAsync("/api/pacientes", Json("{ \"nombre\": \"Ana\" }"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SOLICITUD_INVALIDA", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_SinApellido_Retorna400ConElCampoEnCamelCase()
    {
        // Arrange
        var paciente = new
        {
            nombre = "Ana",
            fechaNacimiento = "1990-05-15",
            email = $"{Guid.NewGuid():N}@mail.com",
            direccion = "Av. Las Flores 789",
            telefono = "555-0001",
            nutricionistaId = Guid.NewGuid(),
        };

        // Act
        var response = await _admin.PostAsJsonAsync("/api/pacientes", paciente);

        // Assert: INC-39 (D2.1), el {campo} del mensaje va en camelCase, como en el JSON.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("SOLICITUD_INVALIDA", "El campo 'apellido' no tiene un valor válido."),
            await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_ConFechaNacimientoMalformada_Retorna400ConElCampoDelJson()
    {
        // Arrange
        var paciente = new
        {
            nombre = "Ana",
            apellido = "Pérez",
            fechaNacimiento = "no-es-fecha",
            email = $"{Guid.NewGuid():N}@mail.com",
            direccion = "Av. Las Flores 789",
            telefono = "555-0001",
            nutricionistaId = Guid.NewGuid(),
        };

        // Act
        var response = await _admin.PostAsJsonAsync("/api/pacientes", paciente);

        // Assert: el lector JSON informa "$.fechaNacimiento" y el mensaje conserva ese nombre.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("SOLICITUD_INVALIDA", "El campo 'fechaNacimiento' no tiene un valor válido."),
            await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_ConCuerpoVacio_Retorna400SolicitudInvalida()
    {
        // Act
        var response = await _admin.PostAsync("/api/pacientes", Json(""));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SOLICITUD_INVALIDA", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_ConNombreEnBlanco_Retorna400NombreRequerido()
    {
        // Act
        var response = await _admin.PostAsJsonAsync("/api/pacientes", ApiHelpers.NuevoPaciente(nombre: "   "));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("NOMBRE_REQUERIDO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_ConNombreMasLargoQueLaColumna_Retorna400DatoFueraDeRango()
    {
        // Act
        var response = await _admin.PostAsJsonAsync("/api/pacientes", ApiHelpers.NuevoPaciente(nombre: new string('a', 150)));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DATO_FUERA_DE_RANGO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarPaciente_ConTipoDeContenidoNoSoportado_Retorna415ConCodigo()
    {
        // Act
        var response = await _admin.PostAsync("/api/pacientes", new StringContent("nombre=Ana", Encoding.UTF8, "text/plain"));

        // Assert
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal(("TIPO_DE_CONTENIDO_NO_SOPORTADO", "El tipo de contenido de la solicitud no está soportado."),
            await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task Pacientes_ConMetodoNoPermitido_Retorna405MetodoNoPermitido()
    {
        // Act
        var response = await _admin.DeleteAsync("/api/pacientes");

        // Assert
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("METODO_NO_PERMITIDO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarConsultaInicial_PacienteInexistente_Retorna400PacienteNoEncontrado()
    {
        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{Guid.NewGuid()}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("PACIENTE_NO_ENCONTRADO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarConsultaInicial_ConPesoFueraDeLaPrecision_Retorna400DatoFueraDeRango()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync(
            $"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial(peso: 99_999_999m));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DATO_FUERA_DE_RANGO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarConsultaInicial_ConPesoCero_Retorna400PesoInvalido()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync(
            $"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial(peso: 0m));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("PESO_INVALIDO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarConsultaInicial_DosVeces_Retorna409ConsultaInicialYaRegistrada()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("CONSULTA_INICIAL_YA_REGISTRADA", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarEvaluacion_ConAdherenciaInexistente_Retorna400AdherenciaInvalida()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync(
            $"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-05", 79m, adherencia: "99"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("ADHERENCIA_INVALIDA", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task RegistrarEvaluacion_SinConsultaInicial_Retorna409ConsultaInicialRequerida()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync(
            $"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-05", 79m));

        // Assert: T29, la consulta inicial va antes que la evaluación de seguimiento.
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(("CONSULTA_INICIAL_REQUERIDA", "El paciente necesita una consulta inicial antes de una evaluación."),
            await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task RegistrarConsultaInicial_PacienteInactivo_Retorna409PacienteInactivo()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsync($"/api/pacientes/{pacienteId}/desactivar", null);

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(("PACIENTE_INACTIVO", "El paciente está inactivo y no admite esta operación."),
            await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task DesactivarPaciente_DosVeces_Retorna409PacienteYaInactivo()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsync($"/api/pacientes/{pacienteId}/desactivar", null);

        // Act
        var response = await _admin.PostAsync($"/api/pacientes/{pacienteId}/desactivar", null);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("PACIENTE_YA_INACTIVO", await ApiHelpers.LeerCodigoAsync(response));
    }

    [Fact]
    public async Task AsignarNutricionista_ConGuidVacio_Retorna400IdInvalido()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var response = await _admin.PostAsJsonAsync(
            $"/api/pacientes/{pacienteId}/asignar-nutricionista", new { nutricionistaId = Guid.Empty });

        // Assert: S27 (D2.1), un id vacío es ID_INVALIDO con el nombre del campo.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("ID_INVALIDO", "El identificador 'nutricionistaId' no tiene un formato válido."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task RegistrarEvaluacion_ConPlanIdVacio_Retorna400IdInvalido()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());
        var evaluacion = new
        {
            fecha = "2026-11-05",
            peso = 79m,
            cintura = 90m,
            cadera = 100m,
            imc = 26.1m,
            observaciones = "Control",
            adherencia = "Alta",
            planId = Guid.Empty,
        };

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", evaluacion);

        // Assert: T29, un plan vacío no se guarda.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("ID_INVALIDO", "El identificador 'planId' no tiene un formato válido."), await ApiHelpers.LeerErrorAsync(response));
    }

    [Fact]
    public async Task RegistrarConsultaInicial_SinNecesidadesEspecificas_Retorna200()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var consulta = new
        {
            fecha = "2026-11-02",
            peso = 80m,
            altura = 1.75m,
            habitosAlimenticios = "Tres comidas al día",
            antecedentesClinicos = "Ninguno",
        };

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", consulta);

        // Assert: INC-31, las necesidades específicas son opcionales (I8 solo exige hábitos y antecedentes).
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task RegistrarEvaluacion_SinObservaciones_Retorna200()
    {
        // Arrange
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());
        var evaluacion = new
        {
            fecha = "2026-11-05",
            peso = 79m,
            cintura = 90m,
            cadera = 100m,
            imc = 26.1m,
            adherencia = "Alta",
            planId = Guid.NewGuid(),
        };

        // Act
        var response = await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", evaluacion);

        // Assert: INC-31, las observaciones de la evaluación son opcionales.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task EventosRecibidos_ConCantidadNegativa_Retorna400CantidadInvalida()
    {
        // Act
        var response = await _admin.GetAsync("/api/integracion/eventos-recibidos?cantidad=-5");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("CANTIDAD_DE_EVENTOS_INVALIDA", await ApiHelpers.LeerCodigoAsync(response));
    }
}
