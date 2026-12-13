using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MsPacientesEvaluacion.Api.Middleware;
using MsPacientesEvaluacion.Api.Seguridad;
using MsPacientesEvaluacion.Application.Commands.AsignarNutricionista;
using MsPacientesEvaluacion.Application.Commands.DesactivarPaciente;
using MsPacientesEvaluacion.Application.Commands.RegistrarConsultaInicial;
using MsPacientesEvaluacion.Application.Commands.RegistrarEvaluacion;
using MsPacientesEvaluacion.Application.Commands.RegistrarPaciente;
using MsPacientesEvaluacion.Application.Queries.ListarPacientes;
using MsPacientesEvaluacion.Application.Queries.ObtenerEntregasPaciente;
using MsPacientesEvaluacion.Application.Queries.ObtenerEvolucionPaciente;
using MsPacientesEvaluacion.Application.Queries.ObtenerPacientePorId;

namespace MsPacientesEvaluacion.Api.Controllers;

// S3: cada acción declara sus roles (matriz de roles del gateway). S4: con rol paciente solo se leen
// los datos propios (claim paciente_id).
[ApiController]
[Route("api/pacientes")]
[Authorize]
public class PacientesController : ControllerBase
{
    private readonly IMediator _mediator;

    public PacientesController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [Authorize(Roles = Roles.Clinicos)]
    public async Task<IActionResult> RegistrarPaciente([FromBody] RegistrarPacienteCommand command)
    {
        var id = await _mediator.Send(command);
        return await PacienteComoSuGet(id);
    }

    [HttpGet]
    [Authorize(Roles = Roles.Clinicos)]
    public async Task<IActionResult> ListarPacientes()
    {
        var pacientes = await _mediator.Send(new ListarPacientesQuery());
        return Ok(pacientes);
    }

    [HttpGet("{id}")]
    [Authorize(Roles = Roles.ClinicosYPaciente)]
    public async Task<IActionResult> ObtenerPorId(Guid id)
    {
        if (!Pertenencia.PuedeAcceder(User, id))
            return RecursoAjeno();

        var paciente = await _mediator.Send(new ObtenerPacientePorIdQuery(id));
        return Ok(paciente);
    }

    // Evolución de las mediciones; el paciente solo ve la suya (S4).
    [HttpGet("{id}/evolucion")]
    [Authorize(Roles = Roles.ClinicosYPaciente)]
    public async Task<IActionResult> ObtenerEvolucion(Guid id)
    {
        if (!Pertenencia.PuedeAcceder(User, id))
            return RecursoAjeno();

        return Ok(await _mediator.Send(new ObtenerEvolucionPacienteQuery(id)));
    }

    // R-4: historial de entregas del catering (constancia o incidencia); el paciente solo ve el suyo (S4).
    [HttpGet("{id}/entregas")]
    [Authorize(Roles = Roles.ClinicosYPaciente)]
    public async Task<IActionResult> ObtenerEntregas(Guid id)
    {
        if (!Pertenencia.PuedeAcceder(User, id))
            return RecursoAjeno();

        return Ok(await _mediator.Send(new ObtenerEntregasPacienteQuery(id)));
    }

    [HttpPost("{id}/consulta-inicial")]
    [Authorize(Roles = Roles.Clinicos)]
    public async Task<IActionResult> RegistrarConsultaInicial(Guid id, [FromBody] RegistrarConsultaInicialRequest request)
    {
        var command = new RegistrarConsultaInicialCommand(
            id,
            request.Fecha,
            request.Peso,
            request.Altura,
            request.HabitosAlimenticios,
            request.AntecedentesClinicos,
            request.NecesidadesEspecificas);

        await _mediator.Send(command);
        return await PacienteComoSuGet(id);
    }

    [HttpPost("{id}/evaluaciones")]
    [Authorize(Roles = Roles.Clinicos)]
    public async Task<IActionResult> RegistrarEvaluacion(Guid id, [FromBody] RegistrarEvaluacionRequest request)
    {
        var command = new RegistrarEvaluacionCommand(
            id,
            request.Fecha,
            request.Peso,
            request.Cintura,
            request.Cadera,
            request.Imc,
            request.Observaciones,
            request.Adherencia,
            request.PlanId);

        await _mediator.Send(command);
        return await PacienteComoSuGet(id);
    }

    [HttpPost("{id}/asignar-nutricionista")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AsignarNutricionista(Guid id, [FromBody] AsignarNutricionistaRequest request)
    {
        await _mediator.Send(new AsignarNutricionistaCommand(id, request.NutricionistaId));
        return await PacienteComoSuGet(id);
    }

    [HttpPost("{id}/desactivar")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DesactivarPaciente(Guid id)
    {
        await _mediator.Send(new DesactivarPacienteCommand(id));
        return await PacienteComoSuGet(id);
    }

    // A5: una creación o un comando responden 200 con el paciente como lo devuelve su GET.
    private async Task<IActionResult> PacienteComoSuGet(Guid id) =>
        Ok(await _mediator.Send(new ObtenerPacientePorIdQuery(id)));

    // D2.1: un recurso ajeno es el mismo caso que un rol insuficiente (mismo código y mensaje).
    private static ObjectResult RecursoAjeno() => RespuestasDeError.ComoResultado(ErroresGenericos.AccesoDenegado);
}
