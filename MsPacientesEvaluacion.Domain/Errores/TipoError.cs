namespace MsPacientesEvaluacion.Domain.Errores;

/// <summary>
/// Clase de error de negocio (S19). La capa web la traduce a HTTP: Validacion ⇒ 400,
/// Conflicto ⇒ 409, NoEncontrado ⇒ 404. Desde el dominio solo salen Validacion y Conflicto.
/// </summary>
public enum TipoError
{
    Validacion,
    Conflicto,
    NoEncontrado,
}
