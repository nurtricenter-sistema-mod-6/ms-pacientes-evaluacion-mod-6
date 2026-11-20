using MediatR;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.IntegrationEvents;
using MsPacientesEvaluacion.Domain.Aggregates;
using MsPacientesEvaluacion.Domain.Events;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Application.Commands.RegistrarPaciente;

public class RegistrarPacienteCommandHandler : IRequestHandler<RegistrarPacienteCommand, Guid>
{
    private readonly IPacienteRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IIntegrationEventOutbox _outbox;
    private readonly TimeProvider _reloj;

    public RegistrarPacienteCommandHandler(
        IPacienteRepository repository,
        IUnitOfWork unitOfWork,
        IIntegrationEventOutbox outbox,
        TimeProvider reloj)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _outbox = outbox;
        _reloj = reloj;
    }

    public async Task<Guid> Handle(RegistrarPacienteCommand request, CancellationToken cancellationToken)
    {
        var contacto = DatosContacto.Crear(request.Email, request.Direccion, request.Telefono);
        var paciente = Paciente.Registrar(
            request.Nombre,
            request.Apellido,
            request.FechaNacimiento,
            contacto,
            request.NutricionistaId,
            request.NroIdentificacion);

        await _repository.Agregar(paciente);

        // Outbox (M4): el evento se encola en el mismo DbContext que el paciente y se confirma
        // en el mismo GuardarCambios; si el guardado falla, no queda evento "fantasma".
        // Lo publica después OutboxPublisherBackgroundService.
        foreach (var evento in paciente.EventosOcurridos)
        {
            if (evento is PacienteRegistrado pacienteRegistrado)
            {
                var integrationEvent = new PacienteRegistradoIntegrationEvent(
                    pacienteRegistrado.PacienteId.Valor,
                    pacienteRegistrado.Nombre,
                    paciente.NroIdentificacion ?? string.Empty,
                    new ContactoPaciente(paciente.Contacto.Telefono, paciente.Contacto.Email, paciente.Contacto.Direccion),
                    _reloj.GetUtcNow().UtcDateTime); // D7: instante del reloj inyectado, en UTC

                _outbox.Enqueuear("paciente.registrado", integrationEvent);
            }
        }
        paciente.LimpiarEventos();

        await _unitOfWork.GuardarCambios(cancellationToken);

        return paciente.Id.Valor;
    }
}
