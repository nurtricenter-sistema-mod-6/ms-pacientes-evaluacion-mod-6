using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using Testcontainers.MsSql;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Infrastructure;

/// <summary>
/// Levanta la API contra un SQL Server real (Testcontainers) con las migraciones reales
/// aplicadas al arrancar (Program.cs), sin broker ni Consul. El contenedor es propio de esta
/// fábrica: los tests no comparten base con nada más y cada uno crea sus propios pacientes,
/// así que no se borra ni se trunca ningún dato.
/// </summary>
public sealed class PacientesApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // D7/D8: instante fijo (10:30 en La Paz) para las fechas de auditoría.
    public static readonly DateTimeOffset InstanteFijo = new(2026, 11, 12, 14, 30, 0, TimeSpan.Zero);

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public RelojFijo Reloj { get; } = new(InstanteFijo);

    private string ConnectionString => new SqlConnectionStringBuilder(_sql.GetConnectionString())
    {
        InitialCatalog = "NurTricenterPacientesTests",
    }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        // El proveedor EventLog de Windows puede recibir logs de los servicios en segundo plano
        // después de liberar el host y romper la limpieza de la colección: los tests solo usan consola.
        builder.ConfigureLogging(logging => logging.ClearProviders().AddConsole());
        builder.UseSetting("Jwt:Secret", TokenDePrueba.Secreto);
        builder.UseSetting("ConnectionStrings:PacientesConnection", ConnectionString);
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.UseSetting("ServiceDiscovery:ServiceId", "");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<PacientesDbContext>>();
            services.AddDbContext<PacientesDbContext>(options => options.UseSqlServer(ConnectionString));

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Reloj);
        });
    }

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();
        // Construye el host: Program.cs aplica las migraciones reales al arrancar.
        _ = Services;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
    }
}

[CollectionDefinition(Nombre)]
public sealed class ApiCollection : ICollectionFixture<PacientesApiFactory>
{
    public const string Nombre = "api-pacientes";
}

/// <summary>Reloj fijo y modificable (adelante o atrás), compartido por la app y los tests (D7).</summary>
public sealed class RelojFijo : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojFijo(DateTimeOffset ahora) => _ahora = ahora;

    public void SetUtcNow(DateTimeOffset ahora) => _ahora = ahora;

    public override DateTimeOffset GetUtcNow() => _ahora.ToUniversalTime();
}
