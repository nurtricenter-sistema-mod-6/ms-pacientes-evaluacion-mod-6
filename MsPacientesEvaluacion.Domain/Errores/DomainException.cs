namespace MsPacientesEvaluacion.Domain.Errores;

/// <summary>
/// Error de negocio con un código del catálogo (<see cref="ErroresPaciente"/>). Es la única
/// excepción que el dominio y los handlers lanzan por una regla o una validación; el
/// middleware de la API la responde como {codigo, mensaje}.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string codigo, string mensaje, TipoError tipo) : base(mensaje)
    {
        Codigo = codigo;
        Tipo = tipo;
    }

    public string Codigo { get; }

    public TipoError Tipo { get; }
}
