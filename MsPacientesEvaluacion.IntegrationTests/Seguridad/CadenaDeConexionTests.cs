using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Seguridad;

// S6 (R-8): ni appsettings.json ni appsettings.Development.json traen la cadena de conexión (lleva la
// contraseña de la base). Sin ConnectionStrings:PacientesConnection (variable
// ConnectionStrings__PacientesConnection, del .env) el servicio no arranca.
public sealed class CadenaDeConexionTests
{
    private sealed class FabricaSinCadena(string entorno) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno);
            builder.UseSetting("Jwt:Secret", "secreto-de-pruebas-de-al-menos-32-bytes-0123456789");
            builder.UseSetting("RabbitMq:Habilitado", "false");
            builder.UseSetting("ServiceDiscovery:ServiceId", "");
            builder.UseSetting("Database:MigrarAlArrancar", "false");
        }
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void Sin_cadena_de_conexion_el_servicio_no_arranca(string entorno)
    {
        // Arrange
        using var fabrica = new FabricaSinCadena(entorno);

        // Act
        var error = Record.Exception(() => fabrica.Services);

        // Assert
        Assert.NotNull(error);
        Assert.Contains("ConnectionStrings:PacientesConnection", error!.ToString());
    }
}
