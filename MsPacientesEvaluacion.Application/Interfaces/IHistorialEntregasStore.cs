using MsPacientesEvaluacion.Application.ReadModels;

namespace MsPacientesEvaluacion.Application.Interfaces;

/// <summary>
/// Puerto del historial de entregas (R-4). No guarda: el procesador de mensajes confirma el cambio
/// junto con la fila del inbox en un solo SaveChanges (M5).
/// </summary>
public interface IHistorialEntregasStore
{
    Task<bool> ExistePacienteAsync(Guid pacienteId, CancellationToken cancellationToken);

    Task<EntregaPaciente?> ObtenerAsync(Guid paradaId, CancellationToken cancellationToken);

    void Agregar(EntregaPaciente entrega);
}
