using MediatR;
using MsPacientesEvaluacion.Application.DTOs;

namespace MsPacientesEvaluacion.Application.Queries.ObtenerEntregasPaciente;

public record ObtenerEntregasPacienteQuery(Guid PacienteId) : IRequest<HistorialEntregasDto>;
