using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Domain.Aggregates;
using MsPacientesEvaluacion.Domain.Entities;
using MsPacientesEvaluacion.Domain.Enums;
using MsPacientesEvaluacion.Domain.Events;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Tests.Domain;

public class PacienteTests
{
    private static DatosContacto ContactoValido() =>
        DatosContacto.Crear("ana@ejemplo.com", "Calle 10 #5-20", "3001234567");

    // --- Registrar ---

    [Fact]
    public void Registrar_ConNutricionistaVacio_LanzaIdInvalido()
    {
        // Act
        var ex = Assert.Throws<DomainException>(() =>
            Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.Empty));

        // Assert: S27 (D2.1), un id vacío es ID_INVALIDO con el nombre del campo.
        Assert.Equal("ID_INVALIDO", ex.Codigo);
        Assert.Equal("El identificador 'nutricionistaId' no tiene un formato válido.", ex.Message);
    }

    [Fact]
    public void AsignarNutricionista_ConGuidVacio_LanzaIdInvalido()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());

        // Act
        var ex = Assert.Throws<DomainException>(() => paciente.AsignarNutricionista(Guid.Empty));

        // Assert
        Assert.Equal("ID_INVALIDO", ex.Codigo);
        Assert.Equal("El identificador 'nutricionistaId' no tiene un formato válido.", ex.Message);
    }

    [Fact]
    public void Registrar_ConDatosValidos_CreaEnEstadoActivo()
    {
        // Arrange
        var contacto = ContactoValido();

        // Act
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), contacto, Guid.NewGuid());

        // Assert
        Assert.Equal(EstadoPaciente.Activo, paciente.Estado);
    }

    [Fact]
    public void Registrar_ConDatosValidos_PublicaEventoPacienteRegistrado()
    {
        // Arrange
        var contacto = ContactoValido();

        // Act
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), contacto, Guid.NewGuid());

        // Assert
        Assert.Contains(paciente.EventosOcurridos, e => e is PacienteRegistrado);
    }

    // --- RegistrarConsultaInicial ---

    [Fact]
    public void RegistrarConsultaInicial_SinConsultaPrevia_AsignaConsulta()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        var anamnesis = Anamnesis.Registrar("Dieta variada", "Sin antecedentes", "");

        // Act
        paciente.RegistrarConsultaInicial(DateOnly.FromDateTime(DateTime.Today), 65m, 1.65m, anamnesis);

        // Assert
        Assert.NotNull(paciente.ConsultaInicial);
    }

    [Fact]
    public void RegistrarConsultaInicial_SinConsultaPrevia_CambiaEstadoAEnEvaluacion()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        var anamnesis = Anamnesis.Registrar("Dieta variada", "Sin antecedentes", "");

        // Act
        paciente.RegistrarConsultaInicial(DateOnly.FromDateTime(DateTime.Today), 65m, 1.65m, anamnesis);

        // Assert
        Assert.Equal(EstadoPaciente.EnEvaluacion, paciente.Estado);
    }

    [Fact]
    public void RegistrarConsultaInicial_ConConsultaExistente_LanzaInvalidOperationException()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        var anamnesis = Anamnesis.Registrar("Dieta variada", "Sin antecedentes", "");
        paciente.RegistrarConsultaInicial(DateOnly.FromDateTime(DateTime.Today), 65m, 1.65m, anamnesis);

        // Act & Assert
        var ex = Assert.Throws<DomainException>(() =>
            paciente.RegistrarConsultaInicial(DateOnly.FromDateTime(DateTime.Today), 70m, 1.65m, anamnesis));
        Assert.Equal("CONSULTA_INICIAL_YA_REGISTRADA", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
    }

    // --- Desactivar ---

    [Fact]
    public void Desactivar_CuandoEstaActivo_CambiaEstadoAInactivo()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());

        // Act
        paciente.Desactivar();

        // Assert
        Assert.Equal(EstadoPaciente.Inactivo, paciente.Estado);
    }

    [Fact]
    public void Desactivar_CuandoYaEstaInactivo_LanzaInvalidOperationException()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        paciente.Desactivar();

        // Act & Assert
        var ex = Assert.Throws<DomainException>(() => paciente.Desactivar());
        Assert.Equal("PACIENTE_YA_INACTIVO", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
    }

    // --- RegistrarEvaluacion ---

    private static Paciente PacienteConConsultaInicial()
    {
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        paciente.RegistrarConsultaInicial(new DateOnly(2026, 11, 2), 66m, 1.65m, Anamnesis.Registrar("Dieta variada", "Sin antecedentes", ""));
        return paciente;
    }

    private static void RegistrarEvaluacionDePrueba(Paciente paciente) =>
        paciente.RegistrarEvaluacion(new DateOnly(2026, 11, 10), 65m, Medidas.Crear(80m, 95m, 23.9m), "Progreso normal", NivelAdherencia.Alta, Guid.NewGuid());

    [Fact]
    public void RegistrarEvaluacion_ConConsultaInicial_AgregaEvaluacion()
    {
        // Arrange
        var paciente = PacienteConConsultaInicial();

        // Act
        RegistrarEvaluacionDePrueba(paciente);

        // Assert
        Assert.Single(paciente.Evaluaciones);
    }

    [Fact]
    public void RegistrarEvaluacion_SinConsultaInicial_LanzaConsultaInicialRequerida()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());

        // Act
        var ex = Assert.Throws<DomainException>(() => RegistrarEvaluacionDePrueba(paciente));

        // Assert: T29, el caso de estudio pone la consulta inicial antes de la evaluación de seguimiento.
        Assert.Equal("CONSULTA_INICIAL_REQUERIDA", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
        Assert.Empty(paciente.Evaluaciones);
    }

    [Fact]
    public void RegistrarEvaluacion_PacienteInactivo_LanzaPacienteInactivo()
    {
        // Arrange
        var paciente = PacienteConConsultaInicial();
        paciente.Desactivar();

        // Act
        var ex = Assert.Throws<DomainException>(() => RegistrarEvaluacionDePrueba(paciente));

        // Assert
        Assert.Equal("PACIENTE_INACTIVO", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
        Assert.Empty(paciente.Evaluaciones);
    }

    [Fact]
    public void RegistrarConsultaInicial_PacienteInactivo_LanzaPacienteInactivo()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        paciente.Desactivar();

        // Act
        var ex = Assert.Throws<DomainException>(() => paciente.RegistrarConsultaInicial(
            new DateOnly(2026, 11, 2), 66m, 1.65m, Anamnesis.Registrar("Dieta variada", "Sin antecedentes", "")));

        // Assert
        Assert.Equal("PACIENTE_INACTIVO", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
        Assert.Null(paciente.ConsultaInicial);
        Assert.Equal(EstadoPaciente.Inactivo, paciente.Estado);
    }

    [Fact]
    public void AsignarNutricionista_PacienteInactivo_LanzaPacienteInactivo()
    {
        // Arrange
        var paciente = Paciente.Registrar("Ana", "López", new DateOnly(1990, 5, 15), ContactoValido(), Guid.NewGuid());
        var nutricionistaOriginal = paciente.NutricionistaId;
        paciente.Desactivar();

        // Act
        var ex = Assert.Throws<DomainException>(() => paciente.AsignarNutricionista(Guid.NewGuid()));

        // Assert
        Assert.Equal("PACIENTE_INACTIVO", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
        Assert.Equal(nutricionistaOriginal, paciente.NutricionistaId);
    }
}
