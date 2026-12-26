using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Models.DTOs;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed class IntegridadService(MecaniCarContext db)
{
    public async Task<ResultadoIntegridad> VerificarAsync(CancellationToken ct = default)
    {
        var propia = db.Database.CurrentTransaction == null;
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx = null;
        try
        {
            if (propia) tx = await db.Database.BeginTransactionAsync(ct);
            var errores = await AlmacenIntegridad.VerificarAsync(db, RegistroEntidadesProtegidas.Todas, ct);
            if (propia) await tx!.RollbackAsync(ct); // Verification never writes.
            return new(errores.Count == 0 ? CondicionIntegridad.Valida : CondicionIntegridad.Comprometida,
                DateTime.UtcNow, 1, null, errores);
        }
        catch
        {
            if (tx != null) try { await tx.RollbackAsync(CancellationToken.None); } catch { }
            return new(CondicionIntegridad.Comprometida, DateTime.UtcNow, 1, null,
                new[] { new ErrorIntegridad("Esquema", null, "VERIFICACION_NO_DISPONIBLE") });
        }
        finally { if (tx != null) await tx.DisposeAsync(); }
    }

    // Technical operation, deliberately NOT registered in any HTTP controller.
    public async Task InicializarAsync(string archivoBackupServidor, bool confirmarLineaBase, bool confirmarVentanaSinEscrituras, CancellationToken ct = default)
    {
        if (!confirmarLineaBase || !confirmarVentanaSinEscrituras || db.Database.CurrentTransaction != null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Inicializacion requiere confirmacion explicita, ventana sin escrituras y contexto nuevo.");
        await VerificarBackupAsync(archivoBackupServidor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await using (var cmd = AlmacenIntegridad.Comando(db, "SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WITH(TABLOCKX,HOLDLOCK)"))
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) != 0)
                throw new InvalidOperationException("Ya existe una linea base. No se sobrescribe ni repara.");
        // Read/validate every table before changing any row; database transaction rolls back on failure.
        var tablas = new List<(EntidadProtegida Entidad, List<FilaIntegridad> Filas)>();
        foreach (var e in RegistroEntidadesProtegidas.Todas.OrderBy(e => e.Tabla, StringComparer.Ordinal))
        {
            var rows = await AlmacenIntegridad.LeerAsync(db, e, ct);
            if (rows.Any(r => r.Dvh != null)) throw new InvalidOperationException("Existen DVH previos sin una linea base completa. Requiere investigacion, no reinicializacion.");
            tablas.Add((e, rows));
        }
        foreach (var (e, rows) in tablas)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var dvh = SerializadorCanonico.Dvh(e.Tabla, rows[i].Valores);
                await AlmacenIntegridad.GuardarDvhAsync(db, e, rows[i], dvh, ct);
                rows[i] = rows[i] with { Dvh = dvh };
            }
            await AlmacenIntegridad.GuardarDvvAsync(db, e, rows, true, ct);
        }
        var errores = await AlmacenIntegridad.VerificarAsync(db, RegistroEntidadesProtegidas.Todas, ct);
        if (errores.Count != 0) throw new IntegridadException(errores);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Migra la linea base cuando una version cambia la lista de campos de entidades ya
    /// protegidas. NO reinicializa ni repara: antes de tocar un solo verificador exige que
    /// toda la historia verifique contra la definicion ANTERIOR. Si una fila fue adulterada,
    /// aborta y no escribe nada. Operacion tecnica, fuera de todo controlador HTTP.
    /// </summary>
    public Task TransicionarAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default) =>
        TransicionarEtapaAsync(0, archivoBackupServidor, confirmarTransicion, confirmarVentanaSinEscrituras, ct);

    // Transición exclusiva de auditoría: admite una base que todavía no hizo la de compras sólo si ésta se hace antes.
    public Task TransicionarAuditoriaAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default) =>
        TransicionarEtapaAsync(1, archivoBackupServidor, confirmarTransicion, confirmarVentanaSinEscrituras, ct);

    // Transición de las tablas de permisos (Familias, Patentes, RolFamilias, FamiliaPatentes). No cambia verificadores
    // existentes: sólo agrega los nuevos.
    public Task TransicionarPermisosAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default) =>
        TransicionarEtapaAsync(2, archivoBackupServidor, confirmarTransicion, confirmarVentanaSinEscrituras, ct);

    // Transición de las excepciones individuales de permisos (PersonaPatentes). La tabla nace vacía: la transición exige que
    // siga vacía y sólo agrega su línea base; no modifica verificadores existentes.
    public Task TransicionarExcepcionesAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default) =>
        TransicionarEtapaAsync(3, archivoBackupServidor, confirmarTransicion, confirmarVentanaSinEscrituras, ct);

    // Etapas históricas en el orden en que se introdujeron: la definición PREVIA de las tablas que cambiaron de campos y
    // las tablas que nacieron en esa etapa (sin línea base en una instalación anterior).
    private static readonly (string Nombre, IReadOnlyList<EntidadProtegida> Previa, IReadOnlyList<string> Nuevas)[] Etapas =
    {
        ("compras", RegistroEntidadesProtegidas.TransicionCompras.DefinicionPrevia, RegistroEntidadesProtegidas.TransicionCompras.TablasNuevas),
        ("auditoria", RegistroEntidadesProtegidas.TransicionAuditoria.DefinicionPrevia, RegistroEntidadesProtegidas.TransicionAuditoria.TablasNuevas),
        ("permisos", Array.Empty<EntidadProtegida>(), RegistroEntidadesProtegidas.TransicionPermisos.TablasNuevas),
        ("excepciones", Array.Empty<EntidadProtegida>(), RegistroEntidadesProtegidas.TransicionExcepciones.TablasNuevas)
    };

    /// <summary>
    /// Definición con la que se calcularon los verificadores de una base cuyas etapas <c>desde</c> en adelante todavía no
    /// se transicionaron: las tablas que cambiaron de campos conservan su definición previa y las tablas nacidas en esas
    /// etapas no tienen línea base (no se verifican, pero su línea base debe estar ausente: no se admiten líneas parciales).
    /// </summary>
    private static (List<EntidadProtegida> Definicion, HashSet<string> SinLineaBase) EstadoHistorico(int desde)
    {
        var pendientes = Etapas.Skip(desde).ToList();
        var previas = pendientes.SelectMany(e => e.Previa).ToDictionary(e => e.Tabla, StringComparer.Ordinal);
        var sinBase = pendientes.SelectMany(e => e.Nuevas).ToHashSet(StringComparer.Ordinal);
        var definicion = RegistroEntidadesProtegidas.Todas.Where(e => !sinBase.Contains(e.Tabla))
            .Select(e => previas.TryGetValue(e.Tabla, out var previa) ? previa : e).ToList();
        return (definicion, sinBase);
    }

    private async Task TransicionarEtapaAsync(int etapa, string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct)
    {
        if (!confirmarTransicion || !confirmarVentanaSinEscrituras || db.Database.CurrentTransaction != null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("La transicion requiere confirmacion explicita, ventana sin escrituras y contexto nuevo.");
        await VerificarBackupAsync(archivoBackupServidor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await using (var cmd = AlmacenIntegridad.Comando(db, "SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WITH(TABLOCKX,HOLDLOCK)"))
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) == 0)
                throw new InvalidOperationException("No hay linea base que migrar. Una instalacion nueva usa inicializar.");

        var (antes, sinBase) = EstadoHistorico(etapa);
        var (despues, sinBaseDespues) = EstadoHistorico(etapa + 1);

        // Una transicion previa o parcial no se sobrescribe ni se repara: ninguna tabla de esta etapa ni de las siguientes
        // puede tener ya un DVV.
        var lista = string.Join(",", sinBase.Select(t => $"'{t}'"));
        await using (var guard = AlmacenIntegridad.Comando(db, $"SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WHERE NombreEntidad IN ({lista})"))
            if (Convert.ToInt64(await guard.ExecuteScalarAsync(ct)) != 0)
                throw new InvalidOperationException("Transicion rechazada: ya existe linea base (total o parcial) de tablas de esta etapa o de las siguientes. No se sobrescribe.");

        // La definicion anterior de auditoria no cubria los metadatos nuevos: no legitimarlos por accidente.
        if (etapa <= 1)
            await using (var guard = AlmacenIntegridad.Comando(db, @"
SELECT (SELECT COUNT_BIG(*) FROM dbo.SesionesAuditoria) +
       (SELECT COUNT_BIG(*) FROM dbo.Auditorias WHERE FechaUtc IS NOT NULL OR Resultado IS NOT NULL OR SesionAuditoriaId IS NOT NULL)"))
                if (Convert.ToInt64(await guard.ExecuteScalarAsync(ct)) != 0)
                    throw new InvalidOperationException("Transición rechazada: existen metadatos de auditoria nuevos o una transición previa. No se sobrescriben.");

        // Una fila de excepciones sin linea base fue escrita fuera del coordinador: no se legitima.
        if (etapa == 3)
            await using (var guard = AlmacenIntegridad.Comando(db, "SELECT COUNT_BIG(*) FROM dbo.PersonaPatentes"))
                if (Convert.ToInt64(await guard.ExecuteScalarAsync(ct)) != 0)
                    throw new InvalidOperationException("Transicion rechazada: PersonaPatentes contiene filas sin linea base. No se legitiman.");

        // 1. Toda la historia debe verificar INTACTA con la definicion con la que se calculo. No se tolera ningun error de
        //    integridad: las tablas sin linea base legitima ya estan excluidas de esta verificacion (y se comprobo que no tienen DVV).
        //    VerificarAsync informa DVV_FALTANTE de TODA tabla registrada: solo se tolera ese error, y solo para las tablas
        //    que legitimamente aun no tienen linea base en este estado historico (ya se comprobo que no tienen DVV).
        var bloqueantes = (await AlmacenIntegridad.VerificarAsync(db, antes, ct))
            .Where(x => !(x.Tipo == "DVV_FALTANTE" && x.Entidad != null && sinBase.Contains(x.Entidad))).ToList();
        if (bloqueantes.Count != 0) throw new IntegridadException(bloqueantes);

        // 2. Recien ahora se escriben los verificadores de ESTA etapa con la definicion vigente. Las etapas siguientes no se tocan.
        var nuevas = Etapas[etapa].Nuevas.ToHashSet(StringComparer.Ordinal);
        var cambiadas = Etapas[etapa].Previa.Select(e => e.Tabla).ToHashSet(StringComparer.Ordinal);
        foreach (var e in RegistroEntidadesProtegidas.Todas
                     .Where(e => cambiadas.Contains(e.Tabla) || nuevas.Contains(e.Tabla))
                     .OrderBy(e => e.Tabla, StringComparer.Ordinal))
        {
            var rows = await AlmacenIntegridad.LeerAsync(db, e, ct);
            for (var i = 0; i < rows.Count; i++)
            {
                var dvh = SerializadorCanonico.Dvh(e.Tabla, rows[i].Valores);
                if (rows[i].Dvh != dvh) await AlmacenIntegridad.GuardarDvhAsync(db, e, rows[i], dvh, ct);
                rows[i] = rows[i] with { Dvh = dvh };
            }
            await AlmacenIntegridad.GuardarDvvAsync(db, e, rows, nuevas.Contains(e.Tabla), ct);
        }

        // 3. Debe quedar valida con el estado historico que corresponde a las etapas todavia pendientes (para la ultima, la
        //    definicion vigente completa), o no se confirma nada.
        var final = (await AlmacenIntegridad.VerificarAsync(db, despues, ct))
            .Where(x => !(x.Tipo == "DVV_FALTANTE" && x.Entidad != null && sinBaseDespues.Contains(x.Entidad))).ToList();
        if (final.Count != 0) throw new IntegridadException(final);
        await tx.CommitAsync(ct);
    }

    private async Task VerificarBackupAsync(string archivo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(archivo)) throw new InvalidOperationException("Se requiere backup previo verificado.");
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd = db.Database.GetDbConnection().CreateCommand();
            cmd.CommandTimeout = 1800;
            var p = cmd.CreateParameter(); p.ParameterName = "@archivo"; p.Value = archivo; cmd.Parameters.Add(p);
            cmd.CommandText = "RESTORE HEADERONLY FROM DISK=@archivo";
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await reader.ReadAsync(ct) || Convert.ToInt32(reader["BackupType"]) != 1 ||
                    !Convert.ToBoolean(reader["HasBackupChecksums"]) ||
                    !string.Equals(Convert.ToString(reader["DatabaseName"]), db.Database.GetDbConnection().Database, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("El backup debe ser FULL con CHECKSUM de esta base.");
                if (await reader.ReadAsync(ct)) throw new InvalidOperationException("Se requiere un archivo con un único backup.");
            }
            cmd.CommandText = "RESTORE VERIFYONLY FROM DISK=@archivo WITH CHECKSUM, STOP_ON_ERROR";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch { throw new InvalidOperationException("No se pudo verificar el backup previo de esta base. Revise archivo y permisos SQL."); }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
