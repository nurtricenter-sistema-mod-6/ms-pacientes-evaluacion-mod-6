using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Seguridad;

// S6 (R-8): appsettings.json no trae el secreto del JWT. Sin Jwt:Secret (variable Jwt__Secret,
// del .env) el servicio no arranca: nunca valida tokens con un secreto conocido.
public sealed class SecretoJwtTests
{
    private sealed class FabricaSinSecreto : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Production: no carga appsettings.Development.json (el único con un secreto, de desarrollo).
            builder.UseEnvironment("Production");
            builder.UseSetting("RabbitMq:Habilitado", "false");
            builder.UseSetting("ServiceDiscovery:ServiceId", "");
            builder.UseSetting("Database:MigrarAlArrancar", "false");
            builder.UseSetting("ConnectionStrings:PacientesConnection", "Server=127.0.0.1,1;Database=NoExiste;User Id=sa;Password=x;TrustServerCertificate=True;Connect Timeout=2;ConnectRetryCount=0");
        }
    }

    [Fact]
    public void Sin_Jwt_Secret_el_servicio_no_arranca()
    {
        // Arrange
        using var fabrica = new FabricaSinSecreto();

        // Act
        var error = Record.Exception(() => fabrica.Services);

        // Assert
        Assert.NotNull(error);
        Assert.Contains("Jwt:Secret", error!.ToString());
    }
}
