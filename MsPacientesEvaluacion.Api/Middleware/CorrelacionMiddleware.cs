using MsPacientesEvaluacion.Infrastructure.Correlacion;

namespace MsPacientesEvaluacion.Api.Middleware;

// H3: primero del pipeline. Toma el X-Correlation-Id recibido (o genera uno si falta o no es
// válido; nunca rechaza la petición), lo deja en el contexto para el outbox y los logs, y lo
// devuelve en toda respuesta, también en los errores.
public sealed class CorrelacionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelacionMiddleware> _logger;

    public CorrelacionMiddleware(RequestDelegate next, ILogger<CorrelacionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var id = ContextoDeCorrelacion.ValidoONuevo(context.Request.Headers[ContextoDeCorrelacion.Cabecera].FirstOrDefault());

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ContextoDeCorrelacion.Cabecera] = id;
            return Task.CompletedTask;
        });

        using (ContextoDeCorrelacion.Establecer(id))
        using (_logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await _next(context);
        }
    }
}
