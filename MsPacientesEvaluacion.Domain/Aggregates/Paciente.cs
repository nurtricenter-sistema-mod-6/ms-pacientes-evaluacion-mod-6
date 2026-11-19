using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Domain.Entities;
using MsPacientesEvaluacion.Domain.Enums;
using MsPacientesEvaluacion.Domain.Events;
using MsPacientesEvaluacion.Domain.ValueObjects;

namespace MsPacientesEvaluacion.Domain.Aggregates;

public class Paciente
{
    public PacienteId Id { get; private set; }
    public string Nombre { get; private set; }
    public string Apellido { get; private set; }
    public DateOnly FechaNacimiento { get; private set; }
    public string? NroIdentificacion { get; private set; }
    public DatosContacto Contacto { get; private set; }
    public Guid NutricionistaId { get; private set; }
    public EstadoPaciente Estado { get; private set; }
    public ConsultaInicial? ConsultaInicial { get; private set; }

    private readonly List<EvaluacionSeguimiento> _evaluaciones = new();
    private readonly List<IDomainEvent> _eventos = new();

    public IReadOnlyList<EvaluacionSeguimiento> Evaluaciones => _evaluaciones.AsReadOnly();
    public IReadOnlyList<IDomainEvent> EventosOcurridos => _eventos.AsReadOnly();

    private Paciente()
    {
        Nombre = null!;
        Apellido = null!;
        Contacto = null!;
    }

    private Paciente(PacienteId id, string nombre, string apellido, DateOnly fechaNacimiento,
        DatosContacto contacto, Guid nutricionistaId, string? nroIdentificacion)
    {
        Id = id;
        NroIdentificacion = nroIdentificacion;
        Nombre = nombre;
        Apellido = apellido;
        FechaNacimiento = fechaNacimiento;
        Contacto = contacto;
        NutricionistaId = nutricionistaId;
        Estado = EstadoPaciente.Activo;
    }

    public static Paciente Registrar(string nombre, string apellido, DateOnly fechaNacimiento,
        DatosContacto contacto, Guid nutricionistaId, string? nroIdentificacion = null)
    {
        if (string.IsNullOrWhiteSpace(nombre)) throw ErroresPaciente.NombreRequerido();
        if (string.IsNullOrWhiteSpace(apellido)) throw ErroresPaciente.ApellidoRequerido();
        if (nutricionistaId == Guid.Empty) throw ErroresPaciente.IdInvalido("nutricionistaId");
        if (contacto is null) throw ErroresPaciente.ContactoRequerido();

        var paciente = new Paciente(PacienteId.Crear(), nombre, apellido, fechaNacimiento, contacto, nutricionistaId,
            string.IsNullOrWhiteSpace(nroIdentificacion) ? null : nroIdentificacion.Trim());
        paciente._eventos.Add(PacienteRegistrado.Crear(paciente.Id, $"{nombre} {apellido}"));
        return paciente;
    }

    public void RegistrarConsultaInicial(DateOnly fecha, decimal peso, decimal altura, Anamnesis anamnesis)
    {
        ExigirActivo();
        if (ConsultaInicial is not null)
            throw ErroresPaciente.ConsultaInicialYaRegistrada();

        ConsultaInicial = Entities.ConsultaInicial.Registrar(fecha, peso, altura, anamnesis);
        Estado = EstadoPaciente.EnEvaluacion;
    }

    public void RegistrarEvaluacion(DateOnly fecha, decimal peso, Medidas medidas,
        string? observaciones, NivelAdherencia adherencia, Guid planId)
    {
        ExigirActivo();
        // T29 (caso de estudio): la evaluación de seguimiento parte de la consulta inicial.
        if (ConsultaInicial is null)
            throw ErroresPaciente.ConsultaInicialRequerida();

        var evaluacion = EvaluacionSeguimiento.Registrar(fecha, peso, medidas, observaciones, adherencia, planId);
        _evaluaciones.Add(evaluacion);
    }

    public void AsignarNutricionista(Guid nutricionistaId)
    {
        ExigirActivo();
        if (nutricionistaId == Guid.Empty)
            throw ErroresPaciente.IdInvalido("nutricionistaId");
        NutricionistaId = nutricionistaId;
    }

    public void Desactivar()
    {
        if (Estado == EstadoPaciente.Inactivo)
            throw ErroresPaciente.PacienteYaInactivo();
        Estado = EstadoPaciente.Inactivo;
    }

    // T29: un paciente inactivo no admite consultas, evaluaciones ni cambio de nutricionista.
    private void ExigirActivo()
    {
        if (Estado == EstadoPaciente.Inactivo)
            throw ErroresPaciente.PacienteInactivo();
    }

    /// <summary>
    /// S14: evolución de las mediciones del paciente. Las evaluaciones se ordenan por fecha y
    /// cada una se compara con la anterior (<see cref="EvaluacionSeguimiento.CompararConAnterior"/>);
    /// la primera no tiene tendencia.
    /// </summary>
    public IReadOnlyList<SeguimientoEvaluacion> EvolucionDeMediciones()
    {
        var ordenadas = _evaluaciones.OrderBy(e => e.Fecha).ToList();
        return ordenadas
            .Select((evaluacion, i) => new SeguimientoEvaluacion(
                evaluacion,
                i == 0 ? null : evaluacion.CompararConAnterior(ordenadas[i - 1])))
            .ToList();
    }

    public void LimpiarEventos() => _eventos.Clear();
}
