using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MsPacientesEvaluacion.Application.Configuration;

namespace MsPacientesEvaluacion.Infrastructure.Persistence;

// S23: FechaCreacion y FechaModificacion de todo lo que se crea o se modifica (Paciente,
// ConsultaInicial, EvaluacionSeguimiento). Son propiedades sombra datetimeoffset que fija la
// capa de persistencia con el reloj inyectado (S21), en la hora de La Paz (-04:00). Un cambio
// en una entidad hija (owned) también actualiza la FechaModificacion de su raíz.
internal static class Auditoria
{
    public const string Creacion = "FechaCreacion";
    public const string Modificacion = "FechaModificacion";

    // Valor para las filas que ya existían al agregar las columnas (migración aditiva).
    public const string ValorPorDefectoSql = "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')";

    public static void Aplicar(ChangeTracker changeTracker, TimeProvider reloj)
    {
        var ahora = ZonaNegocio.Ahora(reloj);
        var entradas = changeTracker.Entries().ToList();

        foreach (var owned in entradas.Where(e => e.Metadata.IsOwned()
                     && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var dueno = BuscarDueno(owned, entradas);
            if (dueno is { State: EntityState.Unchanged })
                dueno.Property(Modificacion).CurrentValue = ahora;
        }

        foreach (var entrada in entradas)
        {
            if (entrada.Metadata.FindProperty(Creacion) is null)
                continue;

            switch (entrada.State)
            {
                case EntityState.Added:
                    entrada.Property(Creacion).CurrentValue = ahora;
                    entrada.Property(Modificacion).CurrentValue = ahora;
                    break;
                case EntityState.Modified:
                    entrada.Property(Creacion).IsModified = false;
                    entrada.Property(Modificacion).CurrentValue = ahora;
                    break;
            }
        }
    }

    // Sube por la cadena de ownership (Paciente -> ConsultaInicial -> Anamnesis) hasta la
    // primera entidad auditada, comparando la clave del owned con la del dueño.
    private static EntityEntry? BuscarDueno(EntityEntry owned, IReadOnlyList<EntityEntry> entradas)
    {
        var actual = owned;
        while (actual.Metadata.FindOwnership() is { } ownership)
        {
            var clave = ownership.Properties.Select(p => actual.Property(p.Name).CurrentValue).ToArray();
            var dueno = entradas.FirstOrDefault(e => e.Metadata == ownership.PrincipalEntityType
                && ownership.PrincipalKey.Properties.Select(p => e.Property(p.Name).CurrentValue).SequenceEqual(clave));
            if (dueno is null)
                return null;
            if (dueno.Metadata.FindProperty(Modificacion) is not null)
                return dueno;
            actual = dueno;
        }

        return null;
    }
}
