using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Domain.Enums;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Domain.Entities;

public class EvaluacionSeguimiento
{
    public EvaluacionId Id { get; private set; }
    public DateOnly Fecha { get; private set; }
    public decimal Peso { get; private set; }
    public Medidas Medidas { get; private set; }
    public string Observaciones { get; private set; }
    public NivelAdherencia Adherencia { get; private set; }
    public Guid PlanId { get; private set; }

    private EvaluacionSeguimiento() { Medidas = null!; Observaciones = null!; }

    private EvaluacionSeguimiento(EvaluacionId id, DateOnly fecha, decimal peso, Medidas medidas,
        string observaciones, NivelAdherencia adherencia, Guid planId)
    {
        Id = id;
        Fecha = fecha;
        Peso = peso;
        Medidas = medidas;
        Observaciones = observaciones;
        Adherencia = adherencia;
        PlanId = planId;
    }

    public static EvaluacionSeguimiento Registrar(DateOnly fecha, decimal peso, Medidas medidas,
        string? observaciones, NivelAdherencia adherencia, Guid planId)
    {
        if (peso <= 0) throw ErroresPaciente.PesoInvalido();
        if (medidas is null) throw ErroresPaciente.MedidasRequeridas();
        // T29 (D6): un plan vacío nunca se guarda como si fuera un plan.
        if (planId == Guid.Empty) throw ErroresPaciente.IdInvalido("planId");

        return new(EvaluacionId.Crear(), fecha, peso, medidas, observaciones ?? string.Empty, adherencia, planId);
    }

    /// <summary>
    /// Compara el peso actual con el de la evaluación anterior.
    /// Retorna "MEJORA" si bajó, "ESTABLE" si no cambió, "RETROCESO" si subió.
    /// </summary>
    public string CompararConAnterior(EvaluacionSeguimiento anterior)
    {
        if (anterior is null) throw ErroresPaciente.EvaluacionAnteriorRequerida();
        return Peso < anterior.Peso ? "MEJORA"
             : Peso == anterior.Peso ? "ESTABLE"
             : "RETROCESO";
    }

    public override bool Equals(object? obj) => obj is EvaluacionSeguimiento other && Id == other.Id;
    public override int GetHashCode() => Id.GetHashCode();
}
