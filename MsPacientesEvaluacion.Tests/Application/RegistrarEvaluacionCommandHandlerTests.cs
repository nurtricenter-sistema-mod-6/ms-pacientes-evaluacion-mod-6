using MsPacientesEvaluacion.Domain.Errores;
using Moq;
using MsPacientesEvaluacion.Application.Commands.RegistrarEvaluacion;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Domain.Aggregates;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Tests.Application;

public class RegistrarEvaluacionCommandHandlerTests
{
    private static Paciente CrearPaciente()
    {
        var contacto = DatosContacto.Crear("carlos@test.com", "Av. 5", "555-7777");
        var paciente = Paciente.Registrar("Carlos", "Mendoza", new DateOnly(1990, 3, 15), contacto, Guid.NewGuid());
        // T29: la evaluación de seguimiento exige la consulta inicial.
        paciente.RegistrarConsultaInicial(new DateOnly(2026, 11, 2), 80m, 1.75m,
            MsPacientesEvaluacion.Domain.Entities.Anamnesis.Registrar("Dieta variada", "Sin antecedentes", ""));
        return paciente;
    }

    private static RegistrarEvaluacionCommand CrearCommand(Guid pacienteId) =>
        new(pacienteId,
            DateOnly.FromDateTime(DateTime.Today),
            75m,
            85m, 95m, 24.5m,
            "Sin observaciones",
            "Alta",
            Guid.NewGuid());

    [Fact]
    public async Task Handle_PacienteExiste_LlamaGuardarCambios()
    {
        // Arrange
        var paciente = CrearPaciente();
        var repoMock = new Mock<IPacienteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PacienteId>())).ReturnsAsync(paciente);

        var uowMock = new Mock<IUnitOfWork>();
        uowMock.Setup(u => u.GuardarCambios(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var command = CrearCommand(Guid.NewGuid());
        var handler = new RegistrarEvaluacionCommandHandler(repoMock.Object, uowMock.Object, new Mock<IIntegrationEventOutbox>().Object);

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert
        uowMock.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("-1")]
    [InlineData("Excelente")]
    [InlineData("")]
    public async Task Handle_AdherenciaInvalida_LanzaArgumentExceptionSinGuardarNiPublicar(string adherencia)
    {
        // Arrange — REGLAS-MINIMAS D2: an undefined value must be a 400, never a persisted value
        var repoMock = new Mock<IPacienteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PacienteId>())).ReturnsAsync(CrearPaciente());
        var uowMock = new Mock<IUnitOfWork>();
        var outboxMock = new Mock<IIntegrationEventOutbox>();
        var command = CrearCommand(Guid.NewGuid()) with { Adherencia = adherencia };
        var handler = new RegistrarEvaluacionCommandHandler(repoMock.Object, uowMock.Object, outboxMock.Object);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Equal("ADHERENCIA_INVALIDA", ex.Codigo);
        uowMock.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Never);
        outboxMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_AdherenciaEnMinusculas_SeAceptaComoAntes()
    {
        // Arrange
        var paciente = CrearPaciente();
        var repoMock = new Mock<IPacienteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PacienteId>())).ReturnsAsync(paciente);
        var uowMock = new Mock<IUnitOfWork>();
        var command = CrearCommand(Guid.NewGuid()) with { Adherencia = "media" };
        var handler = new RegistrarEvaluacionCommandHandler(repoMock.Object, uowMock.Object, new Mock<IIntegrationEventOutbox>().Object);

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert
        uowMock.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_PacienteNoExiste_LanzaKeyNotFoundException()
    {
        // Arrange
        var repoMock = new Mock<IPacienteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PacienteId>())).ReturnsAsync((Paciente?)null);

        var uowMock = new Mock<IUnitOfWork>();

        var command = CrearCommand(Guid.NewGuid());
        var handler = new RegistrarEvaluacionCommandHandler(repoMock.Object, uowMock.Object, new Mock<IIntegrationEventOutbox>().Object);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Equal("PACIENTE_NO_ENCONTRADO", ex.Codigo);
        Assert.Equal(TipoError.NoEncontrado, ex.Tipo);
    }
}
