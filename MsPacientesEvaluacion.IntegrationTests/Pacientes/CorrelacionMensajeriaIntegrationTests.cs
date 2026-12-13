using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Infrastructure.Correlacion;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Outbox;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// H3 contra SQL Server real: cada fila del outbox guarda el correlation_id del contexto, y el
// consumidor establece el del mensaje mientras corre el manejador, así lo que emite lo hereda.
[Collection(ApiCollection.Nombre)]
public sealed class CorrelacionMensajeriaIntegrationTests
{
    private const string RoutingKey = "prueba.correlacion";

    private readonly PacientesApiFactory _factory;

    public CorrelacionMensajeriaIntegrationTests(PacientesApiFactory factory) => _factory = factory;

    [Fact]
    public async Task EscribirOutbox_ConIdEnContexto_LaFilaGuardaEseId()
    {
        // Arrange
        using var contexto = ContextoDeCorrelacion.Establecer("corr-outbox");

        // Act
        var id = await EscribirOutboxAsync();

        // Assert
        Assert.Equal("corr-outbox", (await LeerAsync(id)).CorrelationId);
    }

    [Fact]
    public async Task EscribirOutbox_SinContexto_LaFilaGuardaUnIdNuevo()
    {
        // Act
        var id = await EscribirOutboxAsync();

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", (await LeerAsync(id)).CorrelationId);
    }

    [Fact]
    public async Task Consumidor_MensajeConCorrelationId_ElEventoQueEmiteElManejadorLoHereda()
    {
        // Arrange
        var messageId = Guid.NewGuid().ToString();

        // Act
        var emitido = await ProcesarConManejadorQueEmiteAsync(messageId, correlationId: "corr-entrante");

        // Assert
        Assert.Equal("corr-entrante", (await LeerAsync(emitido)).CorrelationId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("no vale")]
    public async Task Consumidor_MensajeSinCorrelationIdValido_UsaSuMessageId(string? correlationId)
    {
        // Arrange
        var messageId = Guid.NewGuid().ToString();

        // Act
        var emitido = await ProcesarConManejadorQueEmiteAsync(messageId, correlationId);

        // Assert
        Assert.Equal(messageId, (await LeerAsync(emitido)).CorrelationId);
    }

    private async Task<Guid> EscribirOutboxAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PacientesDbContext>();
        scope.ServiceProvider.GetRequiredService<IIntegrationEventOutbox>()
            .Enqueuear(RoutingKey, new { pacienteId = Guid.NewGuid() });
        var id = db.ChangeTracker.Entries<OutboxMessage>().Single().Entity.Id;
        await db.SaveChangesAsync();
        return id;
    }

    // El manejador de prueba emite un evento por el outbox real del mismo scope.
    private async Task<Guid> ProcesarConManejadorQueEmiteAsync(string messageId, string? correlationId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PacientesDbContext>();
        var manejador = new ManejadorQueEmite(scope.ServiceProvider.GetRequiredService<IIntegrationEventOutbox>());
        var procesador = new ProcesadorMensajeIntegracion(db, new[] { manejador }, _factory.Reloj);

        var resultado = await procesador.ProcesarAsync(RoutingKey, messageId, "{}", CancellationToken.None, correlationId);

        Assert.Equal(ResultadoProceso.Procesado, resultado);
        return db.ChangeTracker.Entries<OutboxMessage>().Single().Entity.Id;
    }

    private async Task<OutboxMessage> LeerAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PacientesDbContext>()
            .OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private sealed class ManejadorQueEmite : IManejadorEventoIntegracion
    {
        private readonly IIntegrationEventOutbox _outbox;

        public ManejadorQueEmite(IIntegrationEventOutbox outbox) => _outbox = outbox;

        public string RoutingKey => CorrelacionMensajeriaIntegrationTests.RoutingKey;

        public Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
        {
            _outbox.Enqueuear("prueba.emitido", new { origen = "consumidor" });
            return Task.CompletedTask;
        }
    }
}
