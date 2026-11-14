using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Persistence;
using MsPacientesEvaluacion.IntegrationTests.Infrastructure;
using Xunit;

namespace MsPacientesEvaluacion.IntegrationTests.Pacientes;

// T29 (M3, M5, M6, K4): el inbox contra la base real. Un mensaje reentregado con el mismo
// MessageId se procesa una sola vez, y un payload que viola el contrato no deja fila.
[Collection(ApiCollection.Nombre)]
public class InboxIntegrationTests
{
    private const string RoutingKey = "entrega.confirmada";

    private readonly PacientesApiFactory _factory;

    public InboxIntegrationTests(PacientesApiFactory factory)
    {
        _factory = factory;
    }

    private sealed class ManejadorContador : IManejadorEventoIntegracion
    {
        public int Llamadas { get; private set; }

        public string RoutingKey => InboxIntegrationTests.RoutingKey;

        public Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
        {
            Llamadas++;
            return Task.CompletedTask;
        }
    }

    private async Task<ResultadoProceso> ProcesarAsync(string messageId, string json, IManejadorEventoIntegracion manejador, string routingKey = RoutingKey)
    {
        using var scope = _factory.Services.CreateScope();
        var procesador = new ProcesadorMensajeIntegracion(
            scope.ServiceProvider.GetRequiredService<PacientesDbContext>(), new[] { manejador }, TimeProvider.System);
        return await procesador.ProcesarAsync(routingKey, messageId, json, CancellationToken.None);
    }

    private async Task<int> FilasDelInboxAsync(string messageId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PacientesDbContext>()
            .EventosProcesados.CountAsync(e => e.MessageId == messageId);
    }

    [Fact]
    public async Task MismoMessageIdDosVeces_ProcesaUnaSolaVezYDejaUnaFila()
    {
        // Arrange
        var messageId = Guid.NewGuid().ToString();
        var manejador = new ManejadorContador();
        var json = JsonSerializer.Serialize(new { pacienteId = Guid.NewGuid(), fecha = "2026-11-14" });

        // Act
        var primero = await ProcesarAsync(messageId, json, manejador);
        var segundo = await ProcesarAsync(messageId, json, manejador);

        // Assert
        Assert.Equal(ResultadoProceso.Procesado, primero);
        Assert.Equal(ResultadoProceso.Duplicado, segundo);
        Assert.Equal(1, manejador.Llamadas);
        Assert.Equal(1, await FilasDelInboxAsync(messageId));
    }

    [Fact]
    public async Task PayloadQueNoEsJson_ViolaElContratoYNoDejaFila()
    {
        // Arrange
        var messageId = Guid.NewGuid().ToString();
        var manejador = new ManejadorContador();

        // Act: M3, la excepción de contrato la traduce el consumidor a la DLQ.
        await Assert.ThrowsAnyAsync<JsonException>(() => ProcesarAsync(messageId, "no-es-json", manejador));

        // Assert
        Assert.Equal(0, manejador.Llamadas);
        Assert.Equal(0, await FilasDelInboxAsync(messageId));
    }

    [Fact]
    public async Task RoutingKeySinManejador_NoDejaFila()
    {
        // Arrange
        var messageId = Guid.NewGuid().ToString();
        var manejador = new ManejadorContador();

        // Act
        var resultado = await ProcesarAsync(messageId, "{}", manejador, routingKey: "evento.desconocido");

        // Assert
        Assert.Equal(ResultadoProceso.SinManejador, resultado);
        Assert.Equal(0, manejador.Llamadas);
        Assert.Equal(0, await FilasDelInboxAsync(messageId));
    }
}
