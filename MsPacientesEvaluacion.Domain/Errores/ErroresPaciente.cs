namespace MsPacientesEvaluacion.Domain.Errores;

/// <summary>
/// Catálogo de errores de negocio del BC1 (S19). Cada código es único y estable: los
/// consumidores (Gateway, clientes) lo leen del cuerpo {codigo, mensaje}.
/// </summary>
public static class ErroresPaciente
{
    // --- Validación (400) ---
    public static DomainException NombreRequerido() => Validacion("NOMBRE_REQUERIDO", "El nombre no puede estar vacío.");
    public static DomainException ApellidoRequerido() => Validacion("APELLIDO_REQUERIDO", "El apellido no puede estar vacío.");
    public static DomainException NutricionistaRequerido() => Validacion("NUTRICIONISTA_REQUERIDO", "El nutricionista no puede ser un Guid vacío.");
    public static DomainException ContactoRequerido() => Validacion("CONTACTO_REQUERIDO", "Los datos de contacto son obligatorios.");
    public static DomainException EmailRequerido() => Validacion("EMAIL_REQUERIDO", "El email no puede estar vacío.");
    public static DomainException DireccionRequerida() => Validacion("DIRECCION_REQUERIDA", "La dirección no puede estar vacía.");
    public static DomainException TelefonoRequerido() => Validacion("TELEFONO_REQUERIDO", "El teléfono no puede estar vacío.");
    public static DomainException IdInvalido(string entidad) => Validacion("ID_INVALIDO", $"El identificador de {entidad} no puede ser un Guid vacío.");
    public static DomainException PesoInvalido() => Validacion("PESO_INVALIDO", "El peso debe ser mayor a cero.");
    public static DomainException AlturaInvalida() => Validacion("ALTURA_INVALIDA", "La altura debe ser mayor a cero.");
    public static DomainException CinturaInvalida() => Validacion("CINTURA_INVALIDA", "La cintura debe ser mayor a cero.");
    public static DomainException CaderaInvalida() => Validacion("CADERA_INVALIDA", "La cadera debe ser mayor a cero.");
    public static DomainException ImcInvalido() => Validacion("IMC_INVALIDO", "El IMC debe ser mayor a cero.");
    public static DomainException MedidasRequeridas() => Validacion("MEDIDAS_REQUERIDAS", "Las medidas de la evaluación son obligatorias.");
    public static DomainException HabitosRequeridos() => Validacion("HABITOS_REQUERIDOS", "Los hábitos alimenticios no pueden estar vacíos.");
    public static DomainException AntecedentesRequeridos() => Validacion("ANTECEDENTES_REQUERIDOS", "Los antecedentes clínicos no pueden estar vacíos.");
    public static DomainException AnamnesisRequerida() => Validacion("ANAMNESIS_REQUERIDA", "La anamnesis es obligatoria.");
    public static DomainException EvaluacionAnteriorRequerida() => Validacion("EVALUACION_ANTERIOR_REQUERIDA", "Se necesita la evaluación anterior para comparar.");

    public static DomainException AdherenciaInvalida(string? valor, IEnumerable<string> permitidos) =>
        Validacion("ADHERENCIA_INVALIDA", $"Adherencia '{valor}' no válida. Valores permitidos: {string.Join(", ", permitidos)}.");

    // --- Conflicto de estado (409) ---
    public static DomainException ConsultaInicialYaRegistrada() =>
        new("CONSULTA_INICIAL_YA_REGISTRADA", "El paciente ya tiene una consulta inicial registrada.", TipoError.Conflicto);

    public static DomainException PacienteYaInactivo() =>
        new("PACIENTE_YA_INACTIVO", "El paciente ya está inactivo.", TipoError.Conflicto);

    // --- No encontrado (404) ---
    public static DomainException PacienteNoEncontrado(Guid pacienteId) =>
        new("PACIENTE_NO_ENCONTRADO", $"No existe el paciente '{pacienteId}'.", TipoError.NoEncontrado);

    private static DomainException Validacion(string codigo, string mensaje) => new(codigo, mensaje, TipoError.Validacion);
}
