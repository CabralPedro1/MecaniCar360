using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace MecaniCar360.Data;

public enum EstadoHistorialMigraciones
{
    // No hay esquema: instalación nueva, Migrate() puede crear la migración consolidada.
    BaseNueva,
    // El historial contiene sólo migraciones de este ensamblado.
    Consolidada,
    // Base creada con las 35 migraciones anteriores a la consolidación: no se migra.
    HistorialAnterior,
    // Historial ajeno, mezclado, vacío con tablas o tablas sin historial: no se migra.
    Desconocido
}

public sealed record ResultadoControlHistorial(EstadoHistorialMigraciones Estado, string Diagnostico)
{
    public bool PuedeMigrar => Estado is EstadoHistorialMigraciones.BaseNueva or EstadoHistorialMigraciones.Consolidada;
}

public sealed class BaseIncompatibleException : InvalidOperationException
{
    public BaseIncompatibleException(ResultadoControlHistorial resultado) : base(resultado.Diagnostico) =>
        Resultado = resultado;
    public ResultadoControlHistorial Resultado { get; }
}

// Control previo a Database.Migrate(). Sólo lee: no crea esquema, no siembra, no toca __EFMigrationsHistory
// ni recalcula integridad. Una base con historial anterior se rechaza antes de cualquier escritura.
public static class ControlHistorialMigraciones
{
    // Primera migración de la serie anterior a la consolidación (35 migraciones incrementales).
    public const string MarcadorHistorialAnterior = "20260910030447_InitialCreate";

    public static ResultadoControlHistorial Evaluar(
        bool baseExiste, bool tieneTablas, bool existeHistorial,
        IReadOnlyCollection<string> aplicadas, IReadOnlyCollection<string> conocidas)
    {
        if (!baseExiste || (!tieneTablas && !existeHistorial))
            return new(EstadoHistorialMigraciones.BaseNueva, "Base nueva: se creará el esquema consolidado.");

        if (!tieneTablas || !existeHistorial)
            return new(EstadoHistorialMigraciones.Desconocido,
                "La base tiene un estado inconsistente (" +
                (!existeHistorial ? "hay tablas pero no existe el historial de migraciones" : "existe el historial pero no hay tablas") +
                "). No se modificó nada. Use una base nueva y vacía o restaure un respaldo verificado.");

        if (aplicadas.Count == 0)
            return new(EstadoHistorialMigraciones.Desconocido,
                "La base tiene tablas pero su historial de migraciones está vacío. No se modificó nada. Use una base nueva y vacía.");

        var desconocidas = aplicadas.Where(id => !conocidas.Contains(id)).ToList();
        if (desconocidas.Count == 0)
            return new(EstadoHistorialMigraciones.Consolidada, "Base creada con la migración consolidada.");

        if (aplicadas.Contains(MarcadorHistorialAnterior) && desconocidas.Count == aplicadas.Count)
            return new(EstadoHistorialMigraciones.HistorialAnterior,
                "Esta base fue creada con el historial de migraciones anterior a la consolidación (" + aplicadas.Count +
                " migraciones registradas). Esta versión sólo crea instalaciones nuevas y NO migra bases existentes. " +
                "No se modificó esquema, datos ni integridad. Para usar esta base, ejecute la versión histórica " +
                "(etiqueta Git respaldo/pre-consolidacion-migraciones); para una instalación nueva, cree una base vacía.");

        return new(EstadoHistorialMigraciones.Desconocido,
            "El historial de migraciones de la base no corresponde a esta versión (" + desconocidas.Count +
            " migraciones desconocidas). No se modificó nada. Use una base nueva y vacía o la versión que la creó.");
    }

    public static ResultadoControlHistorial Evaluar(MecaniCarContext context)
    {
        var creador = context.GetService<IRelationalDatabaseCreator>();
        var existe = creador.Exists();
        var tieneTablas = existe && creador.HasTables();
        var existeHistorial = false;
        var aplicadas = new List<string>();
        if (existe)
        {
            var conexion = context.Database.GetDbConnection();
            var abierta = conexion.State == System.Data.ConnectionState.Open;
            if (!abierta) conexion.Open();
            try
            {
                using var cmd = conexion.CreateCommand();
                cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(N'[__EFMigrationsHistory]', N'U') IS NULL THEN 0 ELSE 1 END";
                existeHistorial = Convert.ToInt32(cmd.ExecuteScalar()) == 1;
                if (existeHistorial)
                {
                    cmd.CommandText = "SELECT [MigrationId] FROM [__EFMigrationsHistory]";
                    using var lector = cmd.ExecuteReader();
                    while (lector.Read()) aplicadas.Add(lector.GetString(0));
                }
            }
            finally { if (!abierta) conexion.Close(); }
        }
        return Evaluar(existe, tieneTablas, existeHistorial, aplicadas, context.Database.GetMigrations().ToList());
    }

    public static void ExigirCompatible(MecaniCarContext context)
    {
        var r = Evaluar(context);
        if (!r.PuedeMigrar) throw new BaseIncompatibleException(r);
    }
}
