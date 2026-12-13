namespace MsPacientesEvaluacion.Application.DTOs;

// R-4: entregas del paciente, la más reciente primero. Resultado es ENTREGADA (con Constancia) o
// INCIDENCIA (con Incidencia); el otro bloque es null. Fechas en la hora de La Paz (-04:00).
public record HistorialEntregasDto(Guid PacienteId, List<EntregaPacienteDto> Entregas);

public record EntregaPacienteDto(
    Guid ParadaId,
    Guid RutaId,
    Guid PaqueteId,
    string Resultado,
    DateTimeOffset FechaHora,
    ConstanciaEntregaDto? Constancia,
    IncidenciaEntregaDto? Incidencia,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);

public record ConstanciaEntregaDto(string Tipo, string ReceptorNombre, string UrlEvidencia);

public record IncidenciaEntregaDto(string Motivo, string Descripcion, string? UrlFoto);
