using System.Globalization;
using System.Text;
using System.Text.Json;

namespace MsPacientesEvaluacion.Application.IntegrationEvents.Manejadores;

/// <summary>
/// Lectura tolerante de un payload de integración (M7): acepta camelCase y snake_case. Un campo
/// obligatorio ausente o ilegible lanza ArgumentException, que el consumidor manda a la DLQ (M3).
/// Nunca se inventa un valor (D6): un id en ceros es un id ausente.
/// </summary>
internal readonly struct PayloadEvento
{
    private readonly JsonElement _raiz;

    private PayloadEvento(JsonElement raiz)
    {
        _raiz = raiz;
    }

    public static PayloadEvento Leer(string json)
    {
        var raiz = JsonDocument.Parse(json).RootElement;
        if (raiz.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("El payload no es un objeto JSON.");
        return new PayloadEvento(raiz);
    }

    public PayloadEvento Objeto(string campo) =>
        Buscar(campo) is { ValueKind: JsonValueKind.Object } valor
            ? new PayloadEvento(valor)
            : throw new ArgumentException($"Falta el objeto '{campo}'.");

    public Guid Id(string campo) =>
        Buscar(campo) is { ValueKind: JsonValueKind.String } valor
        && Guid.TryParse(valor.GetString(), out var id) && id != Guid.Empty
            ? id
            : throw new ArgumentException($"El campo '{campo}' no es un identificador válido.");

    public string Texto(string campo) =>
        TextoOpcional(campo) is { Length: > 0 } texto
            ? texto
            : throw new ArgumentException($"Falta el campo '{campo}'.");

    // Valor enumerado del productor: un valor más largo que su columna viola el contrato (DLQ directa)
    // en vez de fallar al guardar y pasar por el reintento de un error transitorio.
    public string Enumerado(string campo, int longitudMaxima) =>
        Texto(campo) is { } texto && texto.Length <= longitudMaxima
            ? texto
            : throw new ArgumentException($"El campo '{campo}' excede {longitudMaxima} caracteres.");

    public string? TextoOpcional(string campo) =>
        Buscar(campo) is { ValueKind: JsonValueKind.String } valor ? valor.GetString() : null;

    // Un productor .NET serializa el DateTime UTC del TimeProvider sin zona: sin zona se asume UTC.
    public DateTimeOffset Instante(string campo) =>
        Buscar(campo) is { ValueKind: JsonValueKind.String } valor
        && DateTimeOffset.TryParse(valor.GetString(), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instante)
            ? instante
            : throw new ArgumentException($"El campo '{campo}' no es un instante válido.");

    private JsonElement? Buscar(string campoCamel)
    {
        if (_raiz.TryGetProperty(campoCamel, out var valor) || _raiz.TryGetProperty(ASnake(campoCamel), out valor))
            return valor;
        return null;
    }

    private static string ASnake(string camel)
    {
        var sb = new StringBuilder(camel.Length + 4);
        foreach (var c in camel)
        {
            if (char.IsUpper(c))
                sb.Append('_').Append(char.ToLowerInvariant(c));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }
}
