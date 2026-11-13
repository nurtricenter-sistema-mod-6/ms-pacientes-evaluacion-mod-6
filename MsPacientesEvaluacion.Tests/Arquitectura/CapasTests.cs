using MsPacientesEvaluacion.Application.Queries.ListarPacientes;
using MsPacientesEvaluacion.Domain.Aggregates;

namespace MsPacientesEvaluacion.Tests.Arquitectura;

// REGLAS-MINIMAS A2 (S9): Application no usa el ORM y Domain no depende de ORM, web ni broker.
public class CapasTests
{
    private static readonly string[] DependenciasProhibidasEnDominio =
    {
        "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "RabbitMQ.Client", "MediatR",
    };

    [Fact]
    public void Application_NoReferenciaEntityFrameworkCore()
    {
        // Arrange
        var application = typeof(ListarPacientesQuery).Assembly;

        // Act
        var referencias = application.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

        // Assert
        Assert.DoesNotContain(referencias, r => r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Domain_NoReferenciaOrmWebNiBroker()
    {
        // Arrange
        var domain = typeof(Paciente).Assembly;

        // Act
        var referencias = domain.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

        // Assert
        Assert.DoesNotContain(referencias, r => DependenciasProhibidasEnDominio.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }
}
