using MsPacientesEvaluacion.Application.Interfaces;
using MsPacientesEvaluacion.Application.ReadModels;
using MsPacientesEvaluacion.Domain.Errores;

namespace MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;

// Registro común de los dos manejadores del historial (R-4).
internal static class HistorialEntregas
{
    public static async Task RegistrarAsync(IHistorialEntregasStore store, EntregaPaciente hecho, CancellationToken cancellationToken)
    {
        // Paciente que este servicio no conoce: es un evento que viola el contrato ⇒ DLQ (M3).
        if (!await store.ExistePacienteAsync(hecho.PacienteId, cancellationToken))
            throw ErroresPaciente.PacienteNoEncontrado(hecho.PacienteId);

        // M6: una parada, una fila; un hecho repetido o anterior no la cambia.
        var actual = await store.ObtenerAsync(hecho.ParadaId, cancellationToken);
        if (actual is null)
            store.Agregar(hecho);
        else
            actual.ActualizarSiEsPosterior(hecho);
    }
}
