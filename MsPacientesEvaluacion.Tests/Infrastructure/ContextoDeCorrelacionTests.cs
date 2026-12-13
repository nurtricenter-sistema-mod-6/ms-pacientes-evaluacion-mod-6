using MsPacientesEvaluacion.Infrastructure.Correlacion;

namespace MsPacientesEvaluacion.Tests.Infrastructure;

// H3 (REGLAS-MINIMAS): el contexto de correlación del flujo en curso.
public class ContextoDeCorrelacionTests
{
    [Fact]
    public void Establecer_AlLiberarse_RestauraElValorAnterior()
    {
        // Arrange
        using var exterior = ContextoDeCorrelacion.Establecer("exterior");

        // Act
        using (ContextoDeCorrelacion.Establecer("interior"))
        {
            Assert.Equal("interior", ContextoDeCorrelacion.Actual);
        }

        // Assert
        Assert.Equal("exterior", ContextoDeCorrelacion.Actual);
    }

    [Theory]
    [InlineData("abc-123_X.y")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public void EsValido_ConCaracteresPermitidosYHasta64_EsVerdadero(string valor) =>
        Assert.True(ContextoDeCorrelacion.EsValido(valor));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("con espacios")]
    [InlineData("acento-é")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]
    public void EsValido_VacioConCaracteresNoPermitidosOMasDe64_EsFalso(string? valor) =>
        Assert.False(ContextoDeCorrelacion.EsValido(valor));

    [Fact]
    public void Nuevo_DevuelveUnGuidDe32Hexadecimales()
    {
        // Act
        var id = ContextoDeCorrelacion.Nuevo();

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", id);
    }

    [Fact]
    public void ValidoONuevo_ConValorValido_LoConserva() =>
        Assert.Equal("corr-1", ContextoDeCorrelacion.ValidoONuevo("corr-1"));

    [Fact]
    public void ValidoONuevo_ConValorInvalido_GeneraUnoNuevo()
    {
        // Act
        var id = ContextoDeCorrelacion.ValidoONuevo("no vale");

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", id);
    }
}
