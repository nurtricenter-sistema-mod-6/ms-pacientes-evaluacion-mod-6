using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.IntegrationTests.Infrastructure;

/// <summary>
/// La API apuntando a un SQL Server inalcanzable (puerto cerrado): simula la base caída para
/// comprobar /health (H2) y el 503 SERVICIO_NO_DISPONIBLE (D2.1). No migra al arrancar.
/// </summary>
public sealed class PacientesApiSinBaseFactory : WebApplicationFactory<Program>
{
    private const string BaseInalcanzable =
        "Server=127.0.0.1,1;Database=NoExiste;User Id=sa;Password=x;TrustServerCertificate=True;Connect Timeout=2;ConnectRetryCount=0";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        // El proveedor EventLog de Windows puede recibir logs de los servicios en segundo plano
        // después de liberar el host y romper la limpieza de la colección: los tests solo usan consola.
        builder.ConfigureLogging(logging => logging.ClearProviders().AddConsole());
        builder.UseSetting("Jwt:Secret", TokenDePrueba.Secreto);
        builder.UseSetting("ConnectionStrings:PacientesConnection", BaseInalcanzable);
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.UseSetting("ServiceDiscovery:ServiceId", "");
        builder.UseSetting("Database:MigrarAlArrancar", "false");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<PacientesDbContext>>();
            services.AddDbContext<PacientesDbContext>(options => options.UseSqlServer(BaseInalcanzable));
        });
    }
}
