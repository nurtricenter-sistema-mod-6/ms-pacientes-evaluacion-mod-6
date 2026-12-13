using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.ReadModels;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Infrastructure.Persistence.Repositories;

// Adaptador del historial de entregas (R-4). Agrega o modifica filas trackeadas y nunca llama a
// SaveChanges: las guarda ProcesadorMensajeIntegracion junto con la fila del inbox (M5).
public sealed class HistorialEntregasStore : IHistorialEntregasStore
{
    private readonly PacientesDbContext _context;

    public HistorialEntregasStore(PacientesDbContext context)
    {
        _context = context;
    }

    public Task<bool> ExistePacienteAsync(Guid pacienteId, CancellationToken cancellationToken)
    {
        var id = PacienteId.De(pacienteId);
        return _context.Pacientes.AnyAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<EntregaPaciente?> ObtenerAsync(Guid paradaId, CancellationToken cancellationToken) =>
        await _context.HistorialEntregas.FindAsync(new object[] { paradaId }, cancellationToken);

    public void Agregar(EntregaPaciente entrega) => _context.HistorialEntregas.Add(entrega);
}
