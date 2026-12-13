using MediatR;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Application.Configuration;
using MsPacientesEvaluacion.Application.DTOs;
using MsPacientesEvaluacion.Application.Queries.ObtenerEntregasPaciente;
using MsPacientesEvaluacion.Application.ReadModels;
using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Domain.ValueObjects;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.Infrastructure.Queries;

// R-4: lee el historial de entregas (read model) sin seguimiento, con sus fechas de auditoría (D8).
public sealed class ObtenerEntregasPacienteQueryHandler : IRequestHandler<ObtenerEntregasPacienteQuery, HistorialEntregasDto>
{
    private readonly PacientesDbContext _context;

    public ObtenerEntregasPacienteQueryHandler(PacientesDbContext context)
    {
        _context = context;
    }

    public async Task<HistorialEntregasDto> Handle(ObtenerEntregasPacienteQuery request, CancellationToken cancellationToken)
    {
        var pacienteId = PacienteId.De(request.PacienteId);
        if (!await _context.Pacientes.AsNoTracking().AnyAsync(p => p.Id == pacienteId, cancellationToken))
            throw ErroresPaciente.PacienteNoEncontrado(request.PacienteId);

        var filas = await _context.HistorialEntregas
            .AsNoTracking()
            .Where(e => e.PacienteId == request.PacienteId)
            .OrderByDescending(e => e.FechaHora)
            .Select(e => new
            {
                Entrega = e,
                Creacion = EF.Property<DateTimeOffset>(e, Auditoria.Creacion),
                Modificacion = EF.Property<DateTimeOffset>(e, Auditoria.Modificacion),
            })
            .ToListAsync(cancellationToken);

        var entregas = filas.Select(f => new EntregaPacienteDto(
                f.Entrega.ParadaId,
                f.Entrega.RutaId,
                f.Entrega.PaqueteId,
                f.Entrega.Resultado,
                ZonaNegocio.EnZona(f.Entrega.FechaHora),
                f.Entrega.Resultado == EntregaPaciente.Entregada
                    ? new ConstanciaEntregaDto(f.Entrega.ConstanciaTipo!, f.Entrega.ReceptorNombre!, f.Entrega.UrlEvidencia!)
                    : null,
                f.Entrega.Resultado == EntregaPaciente.ConIncidencia
                    ? new IncidenciaEntregaDto(f.Entrega.Motivo!, f.Entrega.Descripcion ?? string.Empty, f.Entrega.UrlFoto)
                    : null,
                ZonaNegocio.EnZona(f.Creacion),
                ZonaNegocio.EnZona(f.Modificacion)))
            .ToList();

        return new HistorialEntregasDto(request.PacienteId, entregas);
    }
}
