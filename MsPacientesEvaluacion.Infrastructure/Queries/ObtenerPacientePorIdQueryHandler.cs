using MediatR;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Application.Configuration;
using MsPacientesEvaluacion.Application.DTOs;
using MsPacientesEvaluacion.Application.Queries.ObtenerPacientePorId;
using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Domain.ValueObjects;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.Infrastructure.Queries;

// S9 (A2): lectura sin seguimiento y comparando el id tipado completo, nunca .Valor.
public sealed class ObtenerPacientePorIdQueryHandler : IRequestHandler<ObtenerPacientePorIdQuery, PacienteDetalleDto>
{
    private readonly PacientesDbContext _context;

    public ObtenerPacientePorIdQueryHandler(PacientesDbContext context)
    {
        _context = context;
    }

    public async Task<PacienteDetalleDto> Handle(ObtenerPacientePorIdQuery request, CancellationToken cancellationToken)
    {
        var pacienteId = PacienteId.De(request.PacienteId);

        var paciente = await _context.Pacientes
            .AsNoTracking()
            .Where(p => p.Id == pacienteId)
            .Select(p => new PacienteDetalleDto(
                p.Id.Valor,
                p.Nombre,
                p.Apellido,
                p.FechaNacimiento,
                p.Estado.ToString(),
                p.Contacto.Email,
                p.Contacto.Telefono,
                p.ConsultaInicial != null,
                p.Evaluaciones.Count,
                EF.Property<DateTimeOffset>(p, Auditoria.Creacion),
                EF.Property<DateTimeOffset>(p, Auditoria.Modificacion)))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw ErroresPaciente.PacienteNoEncontrado(request.PacienteId);

        // S23: las fechas se devuelven en UTC-4 (America/La_Paz).
        return paciente with
        {
            FechaCreacion = ZonaNegocio.EnZona(paciente.FechaCreacion),
            FechaModificacion = ZonaNegocio.EnZona(paciente.FechaModificacion),
        };
    }
}
