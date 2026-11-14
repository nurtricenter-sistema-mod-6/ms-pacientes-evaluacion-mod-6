using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace MsPacientesEvaluacion.IntegrationTests.Infrastructure;

/// <summary>
/// Genera un JWT con el mismo secreto, issuer y audience que el API Gateway (ver la sección
/// Jwt de appsettings.json), para probar los endpoints protegidos sin levantar el Gateway.
/// Con rol paciente, <paramref name="pacienteId"/> viaja en el claim paciente_id (S4).
/// </summary>
public static class TokenDePrueba
{
    public static string Generar(string rol, string? pacienteId = null) => Generar(new[] { rol }, pacienteId);

    /// <summary>Con más de un rol el claim viaja como lista JSON (<c>"rol": ["paciente", "admin"]</c>).</summary>
    public static string Generar(string[] roles, string? pacienteId = null)
    {
        var credenciales = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes("nurtricenter-secreto-compartido-2026")),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, "tests") };
        claims.AddRange(roles.Select(rol => new Claim("rol", rol)));
        if (pacienteId is not null)
            claims.Add(new Claim("paciente_id", pacienteId));

        var token = new JwtSecurityToken(
            issuer: "nurtricenter-gateway",
            audience: "nurtricenter-api",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: credenciales);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
