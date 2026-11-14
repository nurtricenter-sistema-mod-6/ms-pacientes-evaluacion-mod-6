using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// S23 (S21): fecha de creación y de modificación las fija la persistencia con el reloj
// inyectado, se guardan como datetimeoffset y se devuelven en UTC-4 (America/La_Paz).
[Collection(ApiCollection.Nombre)]
public class AuditoriaIntegrationTests
{
    private static readonly DateTimeOffset Alta = new(2026, 11, 12, 14, 30, 0, TimeSpan.Zero);       // 10:30 en La Paz
    private static readonly DateTimeOffset Cambio = new(2026, 11, 13, 3, 15, 0, TimeSpan.Zero);      // 23:15 del 12 en La Paz

    private readonly PacientesApiFactory _factory;
    private readonly HttpClient _admin;

    public AuditoriaIntegrationTests(PacientesApiFactory factory)
    {
        _factory = factory;
        _admin = factory.ClienteCon("admin");
    }

    private async Task<JsonElement> ObtenerAsync(Guid pacienteId)
    {
        var json = await _admin.GetStringAsync($"/api/pacientes/{pacienteId}");
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public async Task RegistrarPaciente_ConRelojFijo_DevuelveFechasDeAuditoriaEnUtcMenos4()
    {
        // Arrange
        _factory.Reloj.SetUtcNow(Alta);

        // Act
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        var paciente = await ObtenerAsync(pacienteId);

        // Assert
        Assert.Equal("2026-11-12T10:30:00-04:00", paciente.GetProperty("fechaCreacion").GetString());
        Assert.Equal("2026-11-12T10:30:00-04:00", paciente.GetProperty("fechaModificacion").GetString());
    }

    [Fact]
    public async Task RegistrarPaciente_ConRelojFijo_GuardaLaFechaComoInstanteConDesplazamientoMenos4()
    {
        // Arrange
        _factory.Reloj.SetUtcNow(Alta);

        // Act
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Assert
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PacientesDbContext>();
        var guardada = await context.Pacientes
            .Where(p => p.Id == Domain.ValueObjects.PacienteId.De(pacienteId))
            .Select(p => EF.Property<DateTimeOffset>(p, "FechaCreacion"))
            .SingleAsync();
        Assert.Equal(Alta, guardada);
        Assert.Equal(TimeSpan.FromHours(-4), guardada.Offset);
    }

    [Fact]
    public async Task RegistrarConsultaInicial_MasTarde_ActualizaSoloLaFechaDeModificacion()
    {
        // Arrange
        _factory.Reloj.SetUtcNow(Alta);
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        _factory.Reloj.SetUtcNow(Cambio);

        // Act
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial());
        var paciente = await ObtenerAsync(pacienteId);

        // Assert
        Assert.Equal("2026-11-12T10:30:00-04:00", paciente.GetProperty("fechaCreacion").GetString());
        Assert.Equal("2026-11-12T23:15:00-04:00", paciente.GetProperty("fechaModificacion").GetString());
    }

    [Fact]
    public async Task RegistrarEvaluacion_MasTarde_SellaLaEvaluacionYActualizaElPaciente()
    {
        // Arrange
        _factory.Reloj.SetUtcNow(Alta);
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/consulta-inicial", ApiHelpers.ConsultaInicial()); // T29
        _factory.Reloj.SetUtcNow(Cambio);

        // Act
        await _admin.PostAsJsonAsync($"/api/pacientes/{pacienteId}/evaluaciones", ApiHelpers.Evaluacion("2026-11-12", 79m));
        var paciente = await ObtenerAsync(pacienteId);
        var evolucion = JsonDocument.Parse(await _admin.GetStringAsync($"/api/pacientes/{pacienteId}/evolucion")).RootElement;

        // Assert
        Assert.Equal("2026-11-12T23:15:00-04:00", paciente.GetProperty("fechaModificacion").GetString());
        var evaluacion = evolucion.GetProperty("evaluaciones")[0];
        Assert.Equal("2026-11-12T23:15:00-04:00", evaluacion.GetProperty("fechaCreacion").GetString());
        Assert.Equal("2026-11-12T23:15:00-04:00", evaluacion.GetProperty("fechaModificacion").GetString());
    }

    [Fact]
    public async Task ListarPacientes_DevuelveFechasDeAuditoria()
    {
        // Arrange
        _factory.Reloj.SetUtcNow(Alta);
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Act
        var lista = JsonDocument.Parse(await _admin.GetStringAsync("/api/pacientes")).RootElement;

        // Assert
        var paciente = lista.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == pacienteId);
        Assert.Equal("2026-11-12T10:30:00-04:00", paciente.GetProperty("fechaCreacion").GetString());
    }

    [Fact]
    public async Task RegistrarPaciente_EncolaElEventoConElInstanteDelReloj()
    {
        // Arrange
        _factory.Reloj.SetUtcNow(Alta);

        // Act
        var pacienteId = await ApiHelpers.CrearPacienteAsync(_admin);

        // Assert
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PacientesDbContext>();
        var mensaje = (await context.OutboxMessages.AsNoTracking().Where(m => m.RoutingKey == "paciente.registrado").ToListAsync())
            .Single(m => m.Payload.Contains(pacienteId.ToString()));
        Assert.Equal(Alta.UtcDateTime, mensaje.OcurridoEn);
        Assert.Contains("\"fechaRegistro\":\"2026-11-12T14:30:00Z\"", mensaje.Payload);
    }
}
