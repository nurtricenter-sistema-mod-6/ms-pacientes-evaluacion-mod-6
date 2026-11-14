using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Infrastructure;

/// <summary>Atajos comunes de los tests HTTP: clientes por rol, alta de pacientes y lectura del error.</summary>
public static class ApiHelpers
{
    public static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static HttpClient ClienteCon(this PacientesApiFactory factory, string rol, string? pacienteId = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar(rol, pacienteId));
        return client;
    }

    public static object NuevoPaciente(string nombre = "Luis", string apellido = "Ramírez") => new
    {
        nombre,
        apellido,
        fechaNacimiento = "1990-05-15",
        email = $"{Guid.NewGuid():N}@mail.com",
        direccion = "Av. Las Flores 789",
        telefono = "555-0001",
        nutricionistaId = Guid.NewGuid(),
    };

    public static async Task<Guid> CrearPacienteAsync(HttpClient admin, string nombre = "Luis", string apellido = "Ramírez")
    {
        var response = await admin.PostAsJsonAsync("/api/pacientes", NuevoPaciente(nombre, apellido));
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<IdCreado>(JsonOptions);
        return body!.Id;
    }

    public static object ConsultaInicial(string fecha = "2026-11-02", decimal peso = 80m, decimal altura = 1.75m) => new
    {
        fecha,
        peso,
        altura,
        habitosAlimenticios = "Tres comidas al día",
        antecedentesClinicos = "Ninguno",
        necesidadesEspecificas = "Sin gluten",
    };

    public static object Evaluacion(string fecha, decimal peso, string adherencia = "Alta") => new
    {
        fecha,
        peso,
        cintura = 90m,
        cadera = 100m,
        imc = 26.1m,
        observaciones = "Control",
        adherencia,
        planId = Guid.NewGuid(),
    };

    /// <summary>Todo error responde {codigo, mensaje} (S19): lee el cuerpo y comprueba que el mensaje exista.</summary>
    public static async Task<string> LeerCodigoAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<ErrorDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.Mensaje));
        return body.Codigo;
    }

    /// <summary>S27 (D2.1): los casos genéricos llevan el código y el mensaje exactos del catálogo común.</summary>
    public static async Task<(string Codigo, string Mensaje)> LeerErrorAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<ErrorDto>(JsonOptions);
        Assert.NotNull(body);
        return (body.Codigo, body.Mensaje);
    }

    public sealed record IdCreado(Guid Id);

    public sealed record ErrorDto(string Codigo, string Mensaje);
}
