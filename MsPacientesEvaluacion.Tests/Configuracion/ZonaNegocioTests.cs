using MsPacientesEvaluacion.Application.Configuration;

namespace MsPacientesEvaluacion.Tests.Configuracion;

// S21/S23: el "ahora" del negocio es America/La_Paz (UTC-4, sin horario de verano).
public class ZonaNegocioTests
{
    private sealed class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    [Fact]
    public void Ahora_ConRelojFijoEnUtc_DevuelveLaHoraDeLaPazConDesplazamientoMenos4()
    {
        // Arrange
        var reloj = new RelojFijo(new DateTimeOffset(2026, 11, 13, 2, 0, 0, TimeSpan.Zero));

        // Act
        var ahora = ZonaNegocio.Ahora(reloj);

        // Assert
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 22, 0, 0, TimeSpan.FromHours(-4)), ahora);
        Assert.Equal(TimeSpan.FromHours(-4), ahora.Offset);
    }

    [Fact]
    public void Hoy_PasadaLaMedianocheUtc_SigueSiendoElDiaAnteriorEnLaPaz()
    {
        // Arrange
        var reloj = new RelojFijo(new DateTimeOffset(2026, 11, 13, 2, 0, 0, TimeSpan.Zero));

        // Act
        var hoy = ZonaNegocio.Hoy(reloj);

        // Assert
        Assert.Equal(new DateOnly(2026, 11, 12), hoy);
    }
}
