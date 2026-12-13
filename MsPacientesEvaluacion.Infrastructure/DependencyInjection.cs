using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;
using MsPacientesEvaluacion.Infrastructure.Inbox;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Outbox;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using MsPacientesEvaluacion.Infrastructure.Persistence.Repositories;

namespace MsPacientesEvaluacion.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // D7: reloj inyectable; los tests lo reemplazan por uno fijo.
        services.TryAddSingleton(TimeProvider.System);

        services.AddDbContext<PacientesDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("PacientesConnection")));

        services.AddScoped<IPacienteRepository, PacienteRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Mensajería (RabbitMQ, exchange topic "nurtricenter.events"). Toda la comunicación
        // con los demás microservicios es asíncrona por aquí; no hay llamadas HTTP entre servicios.
        services.Configure<RabbitMqOptions>(configuration.GetSection("RabbitMq"));
        services.AddSingleton<RabbitMqConexion>();
        services.AddSingleton<RabbitMqEventPublisher>();
        services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<RabbitMqEventPublisher>());
        services.AddSingleton<IPublicadorOutbox>(sp => sp.GetRequiredService<RabbitMqEventPublisher>());

        // Patrón Transactional Outbox: el handler escribe en OutboxMessages dentro de la
        // misma transacción que el aggregate (EfOutboxWriter); este BackgroundService la
        // publica a RabbitMQ por separado, garantizando entrega "al menos una vez" aunque
        // el proceso se caiga justo después de guardar en la base.
        services.AddScoped<IIntegrationEventOutbox, EfOutboxWriter>();
        services.AddScoped<ProcesadorOutbox>();
        services.AddHostedService<OutboxPublisherBackgroundService>();

        // Consumo: una cola por servicio, inbox idempotente (EventosProcesados) y DLQ.
        services.AddScoped<IReceivedIntegrationEventsStore, EfReceivedIntegrationEventsStore>();
        services.AddScoped<ProcesadorMensajeIntegracion>();
        services.AddHostedService<ConsumidorEventosIntegracion>();
        // R-4: las entregas e incidencias de ms-logistica alimentan el historial del paciente. Los demás
        // eventos que antes solo iban al log son informativos para este servicio (M8) y no se enlazan.
        services.AddScoped<IHistorialEntregasStore, HistorialEntregasStore>();
        services.AddScoped<IManejadorEventoIntegracion, EntregaConfirmadaManejador>();
        services.AddScoped<IManejadorEventoIntegracion, IncidenciaEntregaRegistradaManejador>();

        return services;
    }
}
