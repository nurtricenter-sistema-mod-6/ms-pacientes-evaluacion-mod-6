namespace MsPacientesEvaluacion.Application.ReadModels;

/// <summary>
/// Read model (no es un agregado) del historial de entregas del paciente (R-4): una fila por parada
/// de ruta, alimentada por entrega.confirmada e incidencia_entrega.registrada de ms-logistica.
/// Logística deja confirmar una parada que antes tuvo una incidencia, así que la fila refleja el
/// hecho más reciente (por FechaHora), sea cual sea el orden de llegada de los mensajes.
/// </summary>
public sealed class EntregaPaciente
{
    public const string Entregada = "ENTREGADA";
    public const string ConIncidencia = "INCIDENCIA";

    // Tope de columna de los valores enumerados del productor (TipoConstancia, MotivoIncidencia).
    public const int LongitudMaximaEnum = 50;

    private EntregaPaciente()
    {
        Resultado = string.Empty;
    }

    public Guid ParadaId { get; private set; }
    public Guid RutaId { get; private set; }
    public Guid PaqueteId { get; private set; }
    public Guid PacienteId { get; private set; }
    public string Resultado { get; private set; }
    public DateTimeOffset FechaHora { get; private set; }

    // Constancia (solo ENTREGADA).
    public string? ConstanciaTipo { get; private set; }
    public string? ReceptorNombre { get; private set; }
    public string? UrlEvidencia { get; private set; }

    // Incidencia (solo INCIDENCIA).
    public string? Motivo { get; private set; }
    public string? Descripcion { get; private set; }
    public string? UrlFoto { get; private set; }

    public static EntregaPaciente Entrega(
        Guid paradaId, Guid rutaId, Guid paqueteId, Guid pacienteId, DateTimeOffset fechaHora,
        string constanciaTipo, string receptorNombre, string urlEvidencia) => new()
    {
        ParadaId = paradaId,
        RutaId = rutaId,
        PaqueteId = paqueteId,
        PacienteId = pacienteId,
        Resultado = Entregada,
        FechaHora = fechaHora,
        ConstanciaTipo = constanciaTipo,
        ReceptorNombre = receptorNombre,
        UrlEvidencia = urlEvidencia,
    };

    public static EntregaPaciente Incidencia(
        Guid paradaId, Guid rutaId, Guid paqueteId, Guid pacienteId, DateTimeOffset fechaHora,
        string motivo, string descripcion, string? urlFoto) => new()
    {
        ParadaId = paradaId,
        RutaId = rutaId,
        PaqueteId = paqueteId,
        PacienteId = pacienteId,
        Resultado = ConIncidencia,
        FechaHora = fechaHora,
        Motivo = motivo,
        Descripcion = descripcion,
        UrlFoto = urlFoto,
    };

    /// <summary>Toma el contenido de un hecho posterior de la misma parada; un hecho igual o anterior no cambia nada (M6).</summary>
    public bool ActualizarSiEsPosterior(EntregaPaciente otro)
    {
        if (otro.ParadaId != ParadaId || otro.FechaHora <= FechaHora)
            return false;

        RutaId = otro.RutaId;
        PaqueteId = otro.PaqueteId;
        PacienteId = otro.PacienteId;
        Resultado = otro.Resultado;
        FechaHora = otro.FechaHora;
        ConstanciaTipo = otro.ConstanciaTipo;
        ReceptorNombre = otro.ReceptorNombre;
        UrlEvidencia = otro.UrlEvidencia;
        Motivo = otro.Motivo;
        Descripcion = otro.Descripcion;
        UrlFoto = otro.UrlFoto;
        return true;
    }
}
