namespace MsPacientesEvaluacion.Api.Seguridad;

/// <summary>
/// Roles del claim "rol" que emite el API Gateway y combinaciones por endpoint (S7, matriz D8
/// del plan de adecuación). Un endpoint nuevo sin roles queda cerrado por la FallbackPolicy.
/// </summary>
public static class Roles
{
    public const string Admin = "admin";
    public const string Nutricionista = "nutricionista";
    public const string Paciente = "paciente";

    public const string Clinicos = Admin + "," + Nutricionista;
    public const string ClinicosYPaciente = Admin + "," + Nutricionista + "," + Paciente;
}
