using MediatR;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Application.Configuration;
using MsPacientesEvaluacion.Application.DTOs;
using MsPacientesEvaluacion.Application.Queries.ListarPacientes;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.Infrastructure.Queries;

// S9 (A2): el handler de lectura vive en Infrastructure; Application solo declara la query.
public sealed class ListarPacientesQueryHandler : IRequestHandler<ListarPacientesQuery, List<PacienteDto>>
{
    private readonly PacientesDbContext _context;

    public ListarPacientesQueryHandler(PacientesDbContext context)
    {
        _context = context;
    }

    public async Task<List<PacienteDto>> Handle(ListarPacientesQuery request, CancellationToken cancellationToken)
    {
        var pacientes = await _context.Pacientes
            .AsNoTracking()
            .Select(p => new PacienteDto(
                p.Id.Valor,
                p.Nombre,
                p.Apellido,
                p.Estado.ToString(),
                p.Evaluaciones.Count,
                EF.Property<DateTimeOffset>(p, Auditoria.Creacion),
                EF.Property<DateTimeOffset>(p, Auditoria.Modificacion)))
            .ToListAsync(cancellationToken);

        // S23: las fechas se devuelven en UTC-4 (America/La_Paz).
        return pacientes
            .Select(p => p with { FechaCreacion = ZonaNegocio.EnZona(p.FechaCreacion), FechaModificacion = ZonaNegocio.EnZona(p.FechaModificacion) })
            .ToList();
    }
}
