using System.Security.Claims;

namespace MsPacientesEvaluacion.Api.Seguridad;

/// <summary>
/// S4: con rol paciente, el recurso tiene que ser suyo. El Gateway emite el claim
/// paciente_id; si falta o no es un Guid, el acceso se niega (403).
/// </summary>
public static class Pertenencia
{
    public const string ClaimPacienteId = "paciente_id";

    public static bool PuedeAcceder(ClaimsPrincipal usuario, Guid pacienteId)
    {
        if (usuario.IsInRole(Roles.Admin) || usuario.IsInRole(Roles.Nutricionista))
            return true;

        return usuario.IsInRole(Roles.Paciente)
            && Guid.TryParse(usuario.FindFirst(ClaimPacienteId)?.Value, out var propio)
            && propio == pacienteId;
    }
}
