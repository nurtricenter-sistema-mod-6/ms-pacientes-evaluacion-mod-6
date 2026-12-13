using System.Text.RegularExpressions;

namespace MsPacientesEvaluacion.Infrastructure.Correlacion;

/// <summary>
/// H3: el X-Correlation-Id del flujo en curso (petición HTTP o mensaje consumido). Vive en un
/// AsyncLocal, así lo ven el outbox y los logs sin pasarlo por parámetro.
/// </summary>
public static class ContextoDeCorrelacion
{
    public const string Cabecera = "X-Correlation-Id";

    private static readonly Regex Formato = new("^[A-Za-z0-9._-]{1,64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly AsyncLocal<string?> Valor = new();

    public static string? Actual => Valor.Value;

    /// <summary>Establece el id; al liberarse restaura el anterior.</summary>
    public static IDisposable Establecer(string id)
    {
        var anterior = Valor.Value;
        Valor.Value = id;
        return new Restaurar(anterior);
    }

    public static bool EsValido(string? valor) => valor is not null && Formato.IsMatch(valor);

    public static string Nuevo() => Guid.NewGuid().ToString("N");

    public static string ValidoONuevo(string? valor) => EsValido(valor) ? valor! : Nuevo();

    private sealed class Restaurar : IDisposable
    {
        private readonly string? _anterior;

        public Restaurar(string? anterior) => _anterior = anterior;

        public void Dispose() => Valor.Value = _anterior;
    }
}
