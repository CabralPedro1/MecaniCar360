using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace MecaniCar360.Services;

public sealed record ResumenAutorregistros(int Recordatorios, int Eliminados, int Conservados);

// Recordatorio (24 h) y vencimiento/limpieza (48 h) de autorregistros públicos no completados.
// El único criterio de "completado" es la activación exitosa (AutorregistroCliente.FechaCierre).
// Abrir el enlace, ver el formulario, enviar datos inválidos o un DNI duplicado no modifican nada.
public sealed class AutorregistroMantenimientoService(MecaniCarContext db, InvitacionClienteService invitaciones,
    AuditoriaService auditoria, AutorregistroOpciones opciones, TimeProvider reloj, ILogger<AutorregistroMantenimientoService> logger)
{
    private const int LoteMaximo = 50;
    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    public async Task<ResumenAutorregistros> EjecutarAsync(CancellationToken ct = default)
    {
        int recordatorios = 0, eliminados = 0, conservados = 0;
        var ahora = Ahora;
        var limite = ahora - opciones.Recordatorio;
        var porRecordar = await db.AutorregistrosCliente.AsNoTracking()
            .Where(a => a.FechaCierre == null && a.FechaVencimiento > ahora && a.FechaReservaRecordatorio == null &&
                        a.FechaRecordatorioEnviado == null && a.FechaSolicitud <= limite)
            .OrderBy(a => a.Id).Select(a => a.Id).Take(LoteMaximo).ToListAsync(ct);
        foreach (var id in porRecordar)
        {
            ct.ThrowIfCancellationRequested();
            if ((await invitaciones.EnviarRecordatorioAsync(id)).Mensaje == "Recordatorio enviado.") recordatorios++;
        }
        var vencidos = await db.AutorregistrosCliente.AsNoTracking()
            .Where(a => a.FechaCierre == null && a.FechaVencimiento <= ahora)
            .OrderBy(a => a.Id).Select(a => a.Id).Take(LoteMaximo).ToListAsync(ct);
        foreach (var id in vencidos)
        {
            ct.ThrowIfCancellationRequested();
            switch (await LimpiarAsync(id))
            {
                case ResultadoLimpieza.Eliminado: eliminados++; break;
                case ResultadoLimpieza.Conservado: conservados++; break;
            }
        }
        return new ResumenAutorregistros(recordatorios, eliminados, conservados);
    }

    public enum ResultadoLimpieza { Omitido, Eliminado, Conservado }

    // Orden de bloqueos idéntico al de activación/emisión: Persona (UPDLOCK,HOLDLOCK) y luego el resto.
    // Todas las decisiones se repiten bajo el bloqueo: una activación concurrente gana o pierde limpiamente.
    internal async Task<ResultadoLimpieza> LimpiarAsync(int autorregistroId)
    {
        if (db.Database.CurrentTransaction != null || db.ChangeTracker.HasChanges()) return ResultadoLimpieza.Omitido;
        var personaId = await db.AutorregistrosCliente.AsNoTracking().Where(a => a.Id == autorregistroId)
            .Select(a => (int?)a.PersonaId).SingleOrDefaultAsync();
        if (!personaId.HasValue) return ResultadoLimpieza.Omitido;
        var anteriores = db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var p = await invitaciones.BloquearPersonaAsync(personaId.Value);
            var a = await db.AutorregistrosCliente.AsNoTracking().SingleOrDefaultAsync(x => x.Id == autorregistroId);
            var ahora = Ahora;
            if (p == null || a == null || a.FechaCierre != null || ahora < a.FechaVencimiento) return ResultadoLimpieza.Omitido;

            if (!await EsEliminableAsync(p))
            {
                await db.AutorregistrosCliente.Where(x => x.Id == a.Id && x.FechaCierre == null).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.FechaCierre, ahora).SetProperty(x => x.MotivoCierre, AutorregistroCliente.MotivoVencidoConservado));
                await invitaciones.InvalidarAsync(p.Id, ahora);
                auditoria.RegistrarAutorregistro("AUTORREGISTRO_VENCIDO", p.Id, "Vencido sin activación.");
                auditoria.RegistrarAutorregistro("AUTORREGISTRO_VENCIDO_CONSERVADO", p.Id,
                    "La Persona se conserva: posee usuario, datos o relaciones propias.");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return ResultadoLimpieza.Conservado;
            }

            await db.InvitacionesCliente.Where(i => i.PersonaId == p.Id).ExecuteDeleteAsync();
            await db.AutorregistrosCliente.Where(x => x.Id == a.Id).ExecuteDeleteAsync();
            // Seguimiento EF: el coordinador actualiza DVH/DVV de Personas y PersonaRoles al eliminar.
            var persona = await db.Personas.Include(x => x.Roles).SingleAsync(x => x.Id == p.Id);
            db.PersonaRoles.RemoveRange(persona.Roles);
            db.Personas.Remove(persona);
            auditoria.RegistrarAutorregistro("AUTORREGISTRO_VENCIDO", p.Id, "Vencido sin activación.");
            auditoria.RegistrarAutorregistro("AUTORREGISTRO_ELIMINADO", p.Id, "Persona sin cuenta ni relaciones eliminada por vencimiento.");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ResultadoLimpieza.Eliminado;
        }
        catch (Exception ex) when (ex is DbUpdateException or SqlException)
        {
            logger.LogWarning("No se pudo limpiar un autorregistro vencido. Tipo: {Tipo}", ex.GetType().Name);
            return ResultadoLimpieza.Omitido;
        }
        finally { invitaciones.DesvincularNuevas(anteriores); }
    }

    // Persona creada sólo por el formulario público y sin ningún vínculo: sin usuario, sin otro rol que CLIENTE
    // otorgado por el sistema, sin datos cargados por el taller, sin invitaciones consumidas o emitidas por personal
    // y sin ninguna fila en cualquier otra tabla que referencie a Persona (descubiertas desde el modelo EF).
    private async Task<bool> EsEliminableAsync(Persona p)
    {
        if (p.Dni != null || !string.IsNullOrWhiteSpace(p.Telefono)) return false;
        if (await db.Usuarios.AnyAsync(u => u.PersonaId == p.Id)) return false;
        if (await db.PersonaRoles.AnyAsync(r => r.PersonaId == p.Id && (r.Rol.Nombre != RolesSistema.CLIENTE || r.OtorgadoPorUsuarioId != null)))
            return false;
        if (await db.InvitacionesCliente.AnyAsync(i => i.PersonaId == p.Id && (i.FechaConsumida != null || i.EmitidaPorUsuarioId != null)))
            return false;
        var permitidas = new[] { typeof(PersonaRol), typeof(InvitacionCliente), typeof(AutorregistroCliente) };
        foreach (var fk in db.Model.FindEntityType(typeof(Persona))!.GetReferencingForeignKeys())
        {
            if (permitidas.Contains(fk.DeclaringEntityType.ClrType)) continue;
            var tabla = fk.DeclaringEntityType.GetTableName();
            if (tabla == null || fk.Properties.Count != 1) return false;
            var id = StoreObjectIdentifier.Table(tabla, fk.DeclaringEntityType.GetSchema());
            var columna = fk.Properties[0].GetColumnName(id);
            var esquema = fk.DeclaringEntityType.GetSchema() ?? "dbo";
#pragma warning disable EF1002 // Esquema, tabla y columna provienen del modelo EF (confiables); el valor va parametrizado.
            var filas = await db.Database.SqlQueryRaw<int>(
                $"SELECT TOP 1 1 AS [Value] FROM [{esquema}].[{tabla}] WHERE [{columna}] = @id", new SqlParameter("@id", p.Id)).ToListAsync();
#pragma warning restore EF1002
            if (filas.Count > 0) return false;
        }
        return true;
    }
}
