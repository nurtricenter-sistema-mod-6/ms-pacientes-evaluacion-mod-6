using MediatR;
using Microsoft.EntityFrameworkCore;
using MsPacientesEvaluacion.Application.Configuration;
using MsPacientesEvaluacion.Application.DTOs;
using MsPacientesEvaluacion.Application.Queries.ObtenerEvolucionPaciente;
using MsPacientesEvaluacion.Domain.Errores;
using MsPacientesEvaluacion.Domain.ValueObjects;
using MsPacientesEvaluacion.Infrastructure.Persistence;

namespace MsPacientesEvaluacion.Infrastructure.Queries;

// S14: la tendencia la calcula el dominio (Paciente.EvolucionDeMediciones); el handler solo
// lee el agregado sin seguimiento y le agrega las fechas de auditoría (S23, UTC-4).
public sealed class ObtenerEvolucionPacienteQueryHandler : IRequestHandler<ObtenerEvolucionPacienteQuery, EvolucionPacienteDto>
{
    private readonly PacientesDbContext _context;

    public ObtenerEvolucionPacienteQueryHandler(PacientesDbContext context)
    {
        _context = context;
    }

    public async Task<EvolucionPacienteDto> Handle(ObtenerEvolucionPacienteQuery request, CancellationToken cancellationToken)
    {
        var pacienteId = PacienteId.De(request.PacienteId);

        var paciente = await _context.Pacientes
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pacienteId, cancellationToken)
            ?? throw ErroresPaciente.PacienteNoEncontrado(request.PacienteId);

        // Las fechas de auditoría son propiedades sombra: se leen con una proyección aparte.
        var auditoria = await _context.Pacientes
            .AsNoTracking()
            .Where(p => p.Id == pacienteId)
            .Select(p => new
            {
                ConsultaCreacion = EF.Property<DateTimeOffset?>(p.ConsultaInicial!, Auditoria.Creacion),
                ConsultaModificacion = EF.Property<DateTimeOffset?>(p.ConsultaInicial!, Auditoria.Modificacion),
                Evaluaciones = p.Evaluaciones.Select(e => new
                {
                    e.Id,
                    Creacion = EF.Property<DateTimeOffset>(e, Auditoria.Creacion),
                    Modificacion = EF.Property<DateTimeOffset>(e, Auditoria.Modificacion),
                }).ToList(),
            })
            .SingleAsync(cancellationToken);

        var fechasEvaluacion = auditoria.Evaluaciones.ToDictionary(e => e.Id);

        ConsultaInicialEvolucionDto? consulta = paciente.ConsultaInicial is { } c
            ? new ConsultaInicialEvolucionDto(
                c.Fecha,
                c.Peso,
                c.Altura,
                ZonaNegocio.EnZona(auditoria.ConsultaCreacion ?? default),
                ZonaNegocio.EnZona(auditoria.ConsultaModificacion ?? default))
            : null;

        var evaluaciones = paciente.EvolucionDeMediciones()
            .Select(s => new EvaluacionEvolucionDto(
                s.Evaluacion.Id.Valor,
                s.Evaluacion.Fecha,
                s.Evaluacion.Peso,
                new MedidasDto(s.Evaluacion.Medidas.Cintura, s.Evaluacion.Medidas.Cadera, s.Evaluacion.Medidas.Imc),
                s.Evaluacion.Adherencia.ToString(),
                s.Evaluacion.Observaciones,
                s.Tendencia,
                ZonaNegocio.EnZona(fechasEvaluacion[s.Evaluacion.Id].Creacion),
                ZonaNegocio.EnZona(fechasEvaluacion[s.Evaluacion.Id].Modificacion)))
            .ToList();

        return new EvolucionPacienteDto(paciente.Id.Valor, consulta, evaluaciones);
    }
}
