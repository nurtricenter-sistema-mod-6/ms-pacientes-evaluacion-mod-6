using MsPacientesEvaluacion.Domain.Entities;

namespace MsPacientesEvaluacion.Domain.Aggregates;

/// <summary>Una evaluación dentro de la evolución del paciente, con su tendencia respecto de la anterior.</summary>
public sealed record SeguimientoEvaluacion(EvaluacionSeguimiento Evaluacion, string? Tendencia);
