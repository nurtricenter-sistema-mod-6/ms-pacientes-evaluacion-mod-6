using MsPacientesEvaluacion.Domain.Errores;
namespace MsPacientesEvaluacion.Domain.ValueObjects;

public sealed record Medidas
{
    public decimal Cintura { get; }
    public decimal Cadera { get; }
    public decimal Imc { get; }

    private Medidas() { } // EF Core

    private Medidas(decimal cintura, decimal cadera, decimal imc)
    {
        Cintura = cintura;
        Cadera = cadera;
        Imc = imc;
    }

    public static Medidas Crear(decimal cintura, decimal cadera, decimal imc)
    {
        if (cintura <= 0) throw ErroresPaciente.CinturaInvalida();
        if (cadera <= 0) throw ErroresPaciente.CaderaInvalida();
        if (imc <= 0) throw ErroresPaciente.ImcInvalido();
        return new(cintura, cadera, imc);
    }
}
