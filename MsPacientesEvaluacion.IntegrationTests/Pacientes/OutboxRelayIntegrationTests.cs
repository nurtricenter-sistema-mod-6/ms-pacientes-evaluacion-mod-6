using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Outbox;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// K4 (M4): el relay del outbox contra SQL Server real, con un publicador falso en lugar del broker.
// Tope de intentos (una fila envenenada no bloquea la cola) y UPDLOCK + READPAST (cada fila
// la publica una sola réplica).
[Collection(ApiCollection.Nombre)]
public sealed class OutboxRelayIntegrationTests
{
    private static readonly DateTime Base = new(2026, 3, 10, 16, 0, 0, DateTimeKind.Utc);

    private readonly PacientesApiFactory _factory;

    public OutboxRelayIntegrationTests(PacientesApiFactory factory) => _factory = factory;

    [Fact]
    public async Task FilaQueFallaSiempre_TrasElTope_SeMarcaFallidaYLaSiguienteSePublica()
    {
        var (envenenada, siguiente) = await SembrarDosFilasAsync();
        var publicador = new PublicadorFalso { FallaSiempre = { envenenada } };

        for (var i = 0; i < ProcesadorOutbox.TopeIntentos; i++)
            await EjecutarCicloAsync(publicador);

        var filaEnvenenada = await LeerAsync(envenenada);
        Assert.Equal(ProcesadorOutbox.TopeIntentos, filaEnvenenada.Intentos);
        Assert.NotNull(filaEnvenenada.FallidoEn);
        Assert.Null(filaEnvenenada.ProcesadoEn);
        Assert.NotNull((await LeerAsync(siguiente)).ProcesadoEn);
        Assert.Equal([siguiente], publicador.Publicados);
    }

    [Fact]
    public async Task BrokerCaido_NoIncrementaIntentos()
    {
        var (primera, _) = await SembrarDosFilasAsync();
        var publicador = new PublicadorFalso { BrokerCaido = true };

        await EjecutarCicloAsync(publicador);

        var fila = await LeerAsync(primera);
        Assert.Equal(0, fila.Intentos);
        Assert.Null(fila.UltimoError);
        Assert.Null(fila.ProcesadoEn);
        Assert.Empty(publicador.Publicados);
    }

    [Fact]
    public async Task FallaUnaVez_IncrementaIntentosYGuardaUltimoError_SinPublicarLasSiguientes()
    {
        var (primera, siguiente) = await SembrarDosFilasAsync();
        var publicador = new PublicadorFalso { FallaSiempre = { primera } };

        await EjecutarCicloAsync(publicador);

        var fila = await LeerAsync(primera);
        Assert.Equal(1, fila.Intentos);
        Assert.Contains("nack simulado", fila.UltimoError);
        Assert.Null(fila.FallidoEn);
        Assert.Null((await LeerAsync(siguiente)).ProcesadoEn);
        Assert.Empty(publicador.Publicados);
    }

    [Fact]
    public async Task DosProcesadoresConcurrentes_CadaFilaSePublicaUnaVez()
    {
        var (primera, siguiente) = await SembrarDosFilasAsync();
        var publicador = new PublicadorFalso { Compuerta = new TaskCompletionSource() };

        // El primer ciclo toma las filas y queda detenido en la compuerta, con la transacción abierta.
        var cicloA = EjecutarCicloAsync(publicador);
        await publicador.PrimeraPublicacionIniciada.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await EjecutarCicloAsync(publicador);
        publicador.Compuerta.SetResult();
        await cicloA;

        Assert.Equal(new[] { primera, siguiente }.Order(), publicador.Publicados.Order());
    }

    [Fact]
    public async Task FilaConCorrelationId_ElPublicadorRecibeEseId()
    {
        // Arrange
        var (primera, _) = await SembrarDosFilasAsync(correlationIdPrimera: "corr-relay");
        var publicador = new PublicadorFalso();

        // Act
        await EjecutarCicloAsync(publicador);

        // Assert: H3, la propiedad AMQP correlation_id sale de la fila.
        Assert.Equal("corr-relay", publicador.CorrelationIds[primera]);
    }

    [Fact]
    public async Task FilaSinCorrelationId_ElPublicadorRecibeElIdDeLaFila()
    {
        // Arrange: una fila anterior a la columna.
        var (primera, _) = await SembrarDosFilasAsync();
        var publicador = new PublicadorFalso();

        // Act
        await EjecutarCicloAsync(publicador);

        // Assert: el mismo valor que su message_id.
        Assert.Equal(primera.ToString(), publicador.CorrelationIds[primera]);
    }

    // Deja sin pendientes la base compartida por la colección y siembra dos filas en orden.
    private async Task<(Guid Primera, Guid Siguiente)> SembrarDosFilasAsync(string? correlationIdPrimera = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PacientesDbContext>();
        await db.OutboxMessages
            .Where(m => m.ProcesadoEn == null && m.FallidoEn == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ProcesadoEn, Base));

        var primera = Guid.NewGuid();
        var siguiente = Guid.NewGuid();
        db.OutboxMessages.AddRange(
            Fila(primera, Base.AddMinutes(1), correlationIdPrimera),
            Fila(siguiente, Base.AddMinutes(2)));
        await db.SaveChangesAsync();
        return (primera, siguiente);
    }

    private static OutboxMessage Fila(Guid id, DateTime ocurridoEn, string? correlationId = null) => new()
    {
        CorrelationId = correlationId,
        Id = id,
        Tipo = "PruebaRelay",
        RoutingKey = "prueba.relay",
        Payload = "{}",
        OcurridoEn = ocurridoEn,
    };

    private async Task EjecutarCicloAsync(PublicadorFalso publicador)
    {
        using var scope = _factory.Services.CreateScope();
        var procesador = new ProcesadorOutbox(
            scope.ServiceProvider.GetRequiredService<PacientesDbContext>(),
            publicador,
            _factory.Reloj,
            NullLogger<ProcesadorOutbox>.Instance);
        await procesador.PublicarPendientesAsync(CancellationToken.None);
    }

    private async Task<OutboxMessage> LeerAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PacientesDbContext>()
            .OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private sealed class PublicadorFalso : IPublicadorOutbox
    {
        private readonly List<Guid> _publicados = [];
        private int _publicacionesIniciadas;

        public bool BrokerCaido { get; init; }
        public HashSet<Guid> FallaSiempre { get; } = [];
        public TaskCompletionSource? Compuerta { get; init; }
        public TaskCompletionSource PrimeraPublicacionIniciada { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Dictionary<Guid, string> CorrelationIds { get; } = [];

        public IReadOnlyList<Guid> Publicados
        {
            get { lock (_publicados) return _publicados.ToList(); }
        }

        public void AsegurarConexion()
        {
            if (BrokerCaido)
                throw new InvalidOperationException("broker caído simulado");
        }

        public async Task PublishRawAsync(string routingKey, string jsonPayload, string messageId, string correlationId, CancellationToken cancellationToken = default)
        {
            AsegurarConexion();
            var id = Guid.Parse(messageId);
            if (FallaSiempre.Contains(id))
                throw new InvalidOperationException("nack simulado");

            // Solo la primera publicación espera en la compuerta; las demás pasan de largo.
            if (Interlocked.Increment(ref _publicacionesIniciadas) == 1)
            {
                PrimeraPublicacionIniciada.TrySetResult();
                if (Compuerta is not null)
                    await Compuerta.Task;
            }

            lock (_publicados)
            {
                _publicados.Add(id);
                CorrelationIds[id] = correlationId;
            }
        }
    }
}
