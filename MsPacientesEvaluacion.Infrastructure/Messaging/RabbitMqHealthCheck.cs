using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MsPacientesEvaluacion.Infrastructure.Messaging;

/// <summary>
/// S8 (H2): /health comprueba que la conexión compartida con RabbitMQ esté abierta (o se pueda
/// abrir). Con RabbitMq:Habilitado=false (tests, sin broker) no hay relay ni consumidor que
/// vigilar: se informa "no configurado" sin marcar la instancia como caída.
/// </summary>
public sealed class RabbitMqHealthCheck : IHealthCheck
{
    private readonly RabbitMqOptions _options;
    private readonly RabbitMqConexion _conexion;

    public RabbitMqHealthCheck(IOptions<RabbitMqOptions> options, RabbitMqConexion conexion)
    {
        _options = options.Value;
        _conexion = conexion;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!_options.Habilitado)
            return HealthCheckResult.Healthy("RabbitMQ no configurado (RabbitMq:Habilitado=false).");

        try
        {
            // ObtenerConexion es síncrono: se espera con el token del health check para no
            // superar el timeout de Consul aunque el broker no responda.
            var conexion = await Task.Run(_conexion.ObtenerConexion, cancellationToken).WaitAsync(cancellationToken);
            return conexion.IsOpen
                ? HealthCheckResult.Healthy("Conexión con RabbitMQ abierta.")
                : HealthCheckResult.Unhealthy("La conexión con RabbitMQ está cerrada.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("RabbitMQ no está disponible.");
        }
    }
}
