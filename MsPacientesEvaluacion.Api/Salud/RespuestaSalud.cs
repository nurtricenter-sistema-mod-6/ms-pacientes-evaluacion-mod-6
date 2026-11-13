using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MsPacientesEvaluacion.Api.Salud;

// S8 (H2): cuerpo JSON de /health. Unhealthy responde 503 (por defecto de MapHealthChecks),
// y Consul deja de enrutar a la instancia. No expone excepciones ni cadenas de conexión.
public static class RespuestaSalud
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static Task EscribirAsync(HttpContext context, HealthReport reporte)
    {
        context.Response.ContentType = "application/json";
        var cuerpo = new
        {
            estado = reporte.Status.ToString(),
            componentes = reporte.Entries.Select(e => new
            {
                nombre = e.Key,
                estado = e.Value.Status.ToString(),
                descripcion = e.Value.Description,
            }),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(cuerpo, SerializerOptions));
    }
}
