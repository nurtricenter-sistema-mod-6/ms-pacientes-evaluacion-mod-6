using MediatR;
using MsPacientesEvaluacion.Application.DTOs;

namespace MsPacientesEvaluacion.Application.Queries.ObtenerEvolucionPaciente;

public record ObtenerEvolucionPacienteQuery(Guid PacienteId) : IRequest<EvolucionPacienteDto>;
