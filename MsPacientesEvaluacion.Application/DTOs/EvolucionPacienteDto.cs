namespace MsPacientesEvaluacion.Application.DTOs;

// S14: consulta inicial y evaluaciones ordenadas por fecha; Tendencia es MEJORA, ESTABLE o
// RETROCESO respecto de la evaluación anterior, y null en la primera.
public record EvolucionPacienteDto(
    Guid PacienteId,
    ConsultaInicialEvolucionDto? ConsultaInicial,
    List<EvaluacionEvolucionDto> Evaluaciones);

public record ConsultaInicialEvolucionDto(
    DateOnly Fecha,
    decimal Peso,
    decimal Altura,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);

public record EvaluacionEvolucionDto(
    Guid Id,
    DateOnly Fecha,
    decimal Peso,
    MedidasDto Medidas,
    string Adherencia,
    string Observaciones,
    string? Tendencia,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);

public record MedidasDto(decimal Cintura, decimal Cadera, decimal Imc);
