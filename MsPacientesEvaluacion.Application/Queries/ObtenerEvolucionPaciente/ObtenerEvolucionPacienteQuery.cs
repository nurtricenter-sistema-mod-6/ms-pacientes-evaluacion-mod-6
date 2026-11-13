using MediatR;
using MsPacientesEvaluacion.Application.DTOs;

namespace MsPacientesEvaluacion.Application.Queries.ObtenerEvolucionPaciente;

// S14: el seguimiento de la evolución de las mediciones de un paciente.
public record ObtenerEvolucionPacienteQuery(Guid PacienteId) : IRequest<EvolucionPacienteDto>;
