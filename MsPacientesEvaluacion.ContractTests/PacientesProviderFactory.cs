using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using Testcontainers.MsSql;
using Xunit;

namespace MsPacientesEvaluacion.ContractTests;

// SQL Server real (Testcontainers) con las migraciones reales, igual que los tests de integración.
public class PacientesProviderFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    private string ConnectionString => new SqlConnectionStringBuilder(_sql.GetConnectionString())
    {
        InitialCatalog = "NurTricenterPacientesPact",
    }.ConnectionString;

    // Host real con Kestrel — usado para todo acceso a Services y ServerUri
    // No usamos this.Services ni this.Server (heredados de WebApplicationFactory)
    // porque tienen un cast forzado a TestServer que falla con Kestrel real
    private IHost? _realHost;

    // URL real de Kestrel — asignada por el SO con puerto libre
    public Uri ServerUri { get; private set; } = null!;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureWebHost(webHost =>
            webHost.UseKestrel().UseUrls("http://127.0.0.1:0"));

        _realHost = base.CreateHost(builder);
        _realHost.Start();

        var server = _realHost.Services.GetRequiredService<IServer>();
        var addresses = server.Features.Get<IServerAddressesFeature>()!;
        ServerUri = new Uri(addresses.Addresses.First());

        return _realHost;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<PacientesDbContext>>();
            services.AddDbContext<PacientesDbContext>(options => options.UseSqlServer(ConnectionString));

            services.AddControllers()
                .AddApplicationPart(typeof(ProviderStateController).Assembly);

            // PactNet no permite headers personalizados en la verificación: se recomienda
            // inyectar el Authorization con un middleware del host de pruebas.
            services.AddSingleton<IStartupFilter, TokenDePruebaStartupFilter>();
        });

        builder.UseEnvironment("Test");
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.UseSetting("ServiceDiscovery:ServiceId", "");
    }

    public Task InitializeAsync() => _sql.StartAsync();

    // Arranca el host real: Program.cs aplica las migraciones de SQL Server al arrancar.
    public void InitializeDatabase() => EnsureHostStarted();

    // Dispara la construcción lazy del host accediendo a this.Server.
    // El InvalidCastException (KestrelServerImpl → TestServer) es esperado y se descarta:
    // ocurre DESPUÉS de que CreateHost ya guardó _realHost — solo el cast interno de la
    // clase base falla, nuestra lógica ya corrió correctamente.
    private void EnsureHostStarted()
    {
        if (_realHost is not null) return;
        try { _ = Server; } catch (InvalidCastException) { }
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        _realHost?.Dispose();
        await _sql.DisposeAsync();
    }
}
