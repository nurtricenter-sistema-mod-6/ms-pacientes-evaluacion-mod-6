using MsPacientesEvaluacion.Domain.Aggregates;
using MsPacientesEvaluacion.Domain.Entities;
using MsPacientesEvaluacion.Domain.Enums;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Tests.Domain;

// I15: el paciente consulta la evolución de sus mediciones; cada evaluación se compara con
// la anterior (CompararConAnterior) y la primera no tiene tendencia.
public class EvolucionMedicionesTests
{
    private static Paciente PacienteConEvaluaciones(params (int dia, decimal peso)[] evaluaciones)
    {
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15),
            DatosContacto.Crear("ana@ejemplo.com", "Calle 10", "3001234567"), Guid.NewGuid());
        // I10: la consulta inicial va antes de cualquier evaluación de seguimiento.
        paciente.RegistrarConsultaInicial(new DateOnly(2026, 11, 1), 82m, 1.75m, Anamnesis.Registrar("Dieta variada", "Sin antecedentes", ""));
        foreach (var (dia, peso) in evaluaciones)
            paciente.RegistrarEvaluacion(new DateOnly(2026, 11, dia), peso, Medidas.Crear(90m, 100m, 26m),
                "Control", NivelAdherencia.Alta, Guid.NewGuid());
        return paciente;
    }

    [Fact]
    public void EvolucionDeMediciones_RegistradasDesordenadas_LasDevuelveOrdenadasPorFecha()
    {
        // Arrange
        var paciente = PacienteConEvaluaciones((20, 78m), (5, 80m), (12, 79m));

        // Act
        var evolucion = paciente.EvolucionDeMediciones();

        // Assert
        Assert.Equal(
            new[] { new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 20) },
            evolucion.Select(e => e.Evaluacion.Fecha));
    }

    [Fact]
    public void EvolucionDeMediciones_PrimeraEvaluacion_NoTieneTendencia()
    {
        // Arrange
        var paciente = PacienteConEvaluaciones((12, 79m), (5, 80m));

        // Act
        var evolucion = paciente.EvolucionDeMediciones();

        // Assert
        Assert.Null(evolucion[0].Tendencia);
    }

    [Fact]
    public void EvolucionDeMediciones_ComparaCadaEvaluacionConLaAnteriorEnFecha()
    {
        // Arrange
        var paciente = PacienteConEvaluaciones((5, 80m), (20, 79m), (12, 78m), (27, 79m));

        // Act
        var evolucion = paciente.EvolucionDeMediciones();

        // Assert: 80 -> 78 MEJORA, 78 -> 79 RETROCESO, 79 -> 79 ESTABLE
        Assert.Equal(new string?[] { null, "MEJORA", "RETROCESO", "ESTABLE" }, evolucion.Select(e => e.Tendencia));
    }

    [Fact]
    public void EvolucionDeMediciones_SinEvaluaciones_DevuelveListaVacia()
    {
        // Arrange
        var paciente = PacienteConEvaluaciones();

        // Act
        var evolucion = paciente.EvolucionDeMediciones();

        // Assert
        Assert.Empty(evolucion);
    }
}
