using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Domain.Events;

/// <summary>
/// Evento de dominio del alta de un paciente. No lleva instante: el dominio no lee el reloj
/// (S21); el handler toma la fecha de registro del TimeProvider inyectado.
/// </summary>
public sealed record PacienteRegistrado(
    PacienteId PacienteId,
    string Nombre) : IDomainEvent
{
    public static PacienteRegistrado Crear(PacienteId pacienteId, string nombre) =>
        new(pacienteId, nombre);
}
