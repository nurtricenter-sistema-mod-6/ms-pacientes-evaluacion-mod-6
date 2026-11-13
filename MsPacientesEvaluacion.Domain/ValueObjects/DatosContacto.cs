using MsPacientesEvaluacion.Domain.Errores;
namespace MsPacientesEvaluacion.Domain.ValueObjects;

public sealed record DatosContacto
{
    public string Email { get; }
    public string Direccion { get; }
    public string Telefono { get; }

    private DatosContacto() { Email = null!; Direccion = null!; Telefono = null!; } // EF Core

    private DatosContacto(string email, string direccion, string telefono)
    {
        Email = email;
        Direccion = direccion;
        Telefono = telefono;
    }

    public static DatosContacto Crear(string email, string direccion, string telefono)
    {
        if (string.IsNullOrWhiteSpace(email)) throw ErroresPaciente.EmailRequerido();
        if (string.IsNullOrWhiteSpace(direccion)) throw ErroresPaciente.DireccionRequerida();
        if (string.IsNullOrWhiteSpace(telefono)) throw ErroresPaciente.TelefonoRequerido();
        return new(email, direccion, telefono);
    }
}
