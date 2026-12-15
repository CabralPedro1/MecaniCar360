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
    public async Task TransicionarAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default)
    {
        if (!confirmarTransicion || !confirmarVentanaSinEscrituras || db.Database.CurrentTransaction != null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("La transicion requiere confirmacion explicita, ventana sin escrituras y contexto nuevo.");
        await VerificarBackupAsync(archivoBackupServidor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await using (var cmd = AlmacenIntegridad.Comando(db, "SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WITH(TABLOCKX,HOLDLOCK)"))
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) == 0)
                throw new InvalidOperationException("No hay linea base que migrar. Una instalacion nueva usa inicializar.");

        var previas = RegistroEntidadesProtegidas.TransicionCompras.DefinicionPrevia;
        var cambiadas = previas.Select(e => e.Tabla).ToHashSet(StringComparer.Ordinal);
        var nuevas = RegistroEntidadesProtegidas.TransicionCompras.TablasNuevas.ToHashSet(StringComparer.Ordinal);

        // 1. La historia tiene que estar intacta: cada entidad se verifica con la definicion
        //    que tenia cuando se calculo su DVH. Lo unico que se tolera es que las tablas que
        //    esta version agrega todavia no tengan DVV.
        var comoEstaba = RegistroEntidadesProtegidas.Todas
            .Where(e => !cambiadas.Contains(e.Tabla) && !nuevas.Contains(e.Tabla))
            .Concat(previas)
            .ToList();
        var antes = await AlmacenIntegridad.VerificarAsync(db, comoEstaba, ct);
        var bloqueantes = antes
            .Where(e => !(nuevas.Contains(e.Entidad) && e.Tipo == "DVV_FALTANTE"))
            .ToList();
        if (bloqueantes.Count != 0) throw new IntegridadException(bloqueantes);

        // 2. Recien ahora se recalculan los verificadores con la definicion nueva.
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

        // 3. Y tiene que quedar valida con la definicion vigente, o no se confirma nada.
        var despues = await AlmacenIntegridad.VerificarAsync(db, RegistroEntidadesProtegidas.Todas, ct);
        if (despues.Count != 0) throw new IntegridadException(despues);
        await tx.CommitAsync(ct);
    }

    // Transición exclusiva de auditoría sobre una instalación que ya completó la transición de compras.
    public async Task TransicionarAuditoriaAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default)
    {
        if (!confirmarTransicion || !confirmarVentanaSinEscrituras || db.Database.CurrentTransaction != null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("La transicion requiere confirmacion explicita, ventana sin escrituras y contexto nuevo.");
        await VerificarBackupAsync(archivoBackupServidor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await using (var cmd = AlmacenIntegridad.Comando(db, "SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WITH(TABLOCKX,HOLDLOCK)"))
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) == 0)
                throw new InvalidOperationException("No hay linea base que migrar. Una instalacion nueva usa inicializar.");

        // La definición anterior no cubría los metadatos nuevos. No legitimarlos por accidente.
        await using (var guard = AlmacenIntegridad.Comando(db, @"
SELECT (SELECT COUNT_BIG(*) FROM dbo.SesionesAuditoria) +
       (SELECT COUNT_BIG(*) FROM dbo.Auditorias WHERE FechaUtc IS NOT NULL OR Resultado IS NOT NULL OR SesionAuditoriaId IS NOT NULL) +
       (SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WHERE NombreEntidad = 'SesionesAuditoria')"))
            if (Convert.ToInt64(await guard.ExecuteScalarAsync(ct)) != 0)
                throw new InvalidOperationException("Transición rechazada: existen metadatos nuevos o una transición previa. No se sobrescriben.");

        var previas = RegistroEntidadesProtegidas.TransicionAuditoria.DefinicionPrevia;
        var cambiadas = previas.Select(e => e.Tabla).ToHashSet(StringComparer.Ordinal);
        var nuevas = RegistroEntidadesProtegidas.TransicionAuditoria.TablasNuevas.ToHashSet(StringComparer.Ordinal);

        // 1. La historia tiene que estar intacta: cada entidad se verifica con la definicion
        //    que tenia cuando se calculo su DVH. Lo unico que se tolera es que las tablas que
        //    esta version agrega todavia no tengan DVV.
        var comoEstaba = RegistroEntidadesProtegidas.Todas
            .Where(e => !cambiadas.Contains(e.Tabla) && !nuevas.Contains(e.Tabla))
            .Concat(previas)
            .ToList();
        var antes = await AlmacenIntegridad.VerificarAsync(db, comoEstaba, ct);
        var bloqueantes = antes
            .Where(e => !(nuevas.Contains(e.Entidad) && e.Tipo == "DVV_FALTANTE"))
            .ToList();
        if (bloqueantes.Count != 0) throw new IntegridadException(bloqueantes);

        // 2. Recien ahora se recalculan los verificadores con la definicion nueva.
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

        // 3. Y tiene que quedar valida con la definicion vigente, o no se confirma nada.
        var despues = await AlmacenIntegridad.VerificarAsync(db, RegistroEntidadesProtegidas.Todas, ct);
        if (despues.Count != 0) throw new IntegridadException(despues);
        await tx.CommitAsync(ct);
    }

    // Transición de las tablas de permisos (Familias, Patentes, RolFamilias, FamiliaPatentes) sobre una
    // instalación que ya tiene línea base del resto. No cambia verificadores existentes: sólo agrega los nuevos.
    public async Task TransicionarPermisosAsync(string archivoBackupServidor, bool confirmarTransicion, bool confirmarVentanaSinEscrituras, CancellationToken ct = default)
    {
        if (!confirmarTransicion || !confirmarVentanaSinEscrituras || db.Database.CurrentTransaction != null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("La transicion requiere confirmacion explicita, ventana sin escrituras y contexto nuevo.");
        await VerificarBackupAsync(archivoBackupServidor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await using (var cmd = AlmacenIntegridad.Comando(db, "SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WITH(TABLOCKX,HOLDLOCK)"))
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) == 0)
                throw new InvalidOperationException("No hay linea base que migrar. Una instalacion nueva usa inicializar.");

        var nuevas = RegistroEntidadesProtegidas.TransicionPermisos.TablasNuevas.ToHashSet(StringComparer.Ordinal);

        // Una transicion previa o parcial no se sobrescribe ni se repara.
        await using (var guard = AlmacenIntegridad.Comando(db,
            "SELECT COUNT_BIG(*) FROM dbo.DigitosVerificadoresVerticales WHERE NombreEntidad IN ('Familias','Patentes','RolFamilias','FamiliaPatentes')"))
            if (Convert.ToInt64(await guard.ExecuteScalarAsync(ct)) != 0)
                throw new InvalidOperationException("Transicion rechazada: ya existe linea base de las tablas de permisos. No se sobrescribe.");

        // 1. El resto de la historia debe verificar intacto; solo se tolera DVV_FALTANTE de las tablas nuevas.
        var comoEstaba = RegistroEntidadesProtegidas.Todas.Where(e => !nuevas.Contains(e.Tabla)).ToList();
        var bloqueantes = (await AlmacenIntegridad.VerificarAsync(db, comoEstaba, ct))
            .Where(e => !(nuevas.Contains(e.Entidad) && e.Tipo == "DVV_FALTANTE")).ToList();
        if (bloqueantes.Count != 0) throw new IntegridadException(bloqueantes);

        // 2. Linea base de las tablas nuevas, tal como estan hoy (no se legitima ningun otro cambio).
        foreach (var e in RegistroEntidadesProtegidas.Todas.Where(e => nuevas.Contains(e.Tabla)).OrderBy(e => e.Tabla, StringComparer.Ordinal))
        {
            var rows = await AlmacenIntegridad.LeerAsync(db, e, ct);
            for (var i = 0; i < rows.Count; i++)
            {
                var dvh = SerializadorCanonico.Dvh(e.Tabla, rows[i].Valores);
                await AlmacenIntegridad.GuardarDvhAsync(db, e, rows[i], dvh, ct);
                rows[i] = rows[i] with { Dvh = dvh };
            }
            await AlmacenIntegridad.GuardarDvvAsync(db, e, rows, true, ct);
        }

        // 3. Debe quedar valida con la definicion vigente, o no se confirma nada.
        var despues = await AlmacenIntegridad.VerificarAsync(db, RegistroEntidadesProtegidas.Todas, ct);
        if (despues.Count != 0) throw new IntegridadException(despues);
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
                if (await reader.ReadAsync(ct)) throw new InvalidOperationException("Se requiere un archivo con un unico backup.");
            }
            cmd.CommandText = "RESTORE VERIFYONLY FROM DISK=@archivo WITH CHECKSUM, STOP_ON_ERROR";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch { throw new InvalidOperationException("No se pudo verificar el backup previo de esta base. Revise archivo y permisos SQL."); }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
