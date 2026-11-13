using MsPacientesEvaluacion.Domain.Errores;
namespace MsPacientesEvaluacion.Domain.ValueObjects;

public readonly record struct AnamnesisId
{
    public Guid Valor { get; }
    private AnamnesisId(Guid valor) => Valor = valor;
    public static AnamnesisId Crear() => new(Guid.NewGuid());
    public static AnamnesisId De(Guid valor)
    {
        if (valor == Guid.Empty) throw ErroresPaciente.IdInvalido("la anamnesis");
        return new(valor);
    }
}
