using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.ReadModels;

namespace MsPacientesEvaluacion.Tests.IntegrationEvents;

// Doble en memoria del puerto: aplica la misma regla de «el más reciente gana» que el adaptador real.
internal sealed class HistorialEntregasStoreFalso : IHistorialEntregasStore
{
    private readonly HashSet<Guid> _pacientes;

    public HistorialEntregasStoreFalso(params Guid[] pacientesConocidos)
    {
        _pacientes = pacientesConocidos.ToHashSet();
    }

    public Dictionary<Guid, EntregaPaciente> Entregas { get; } = new();

    public Task<bool> ExistePacienteAsync(Guid pacienteId, CancellationToken cancellationToken) =>
        Task.FromResult(_pacientes.Contains(pacienteId));

    public Task<EntregaPaciente?> ObtenerAsync(Guid paradaId, CancellationToken cancellationToken) =>
        Task.FromResult(Entregas.GetValueOrDefault(paradaId));

    public void Agregar(EntregaPaciente entrega) => Entregas.Add(entrega.ParadaId, entrega);
}
