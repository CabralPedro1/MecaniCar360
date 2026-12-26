using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed record AuditoriaDato(string Etiqueta, int Cantidad);

/// Indicadores calculados sólo con los registros que cumplen el filtro activo (nada se estima ni se inventa).
public sealed class AuditoriaResumen
{
    public int Total { get; set; }
    public int LoginExitosos { get; set; }
    public int LoginFallidos { get; set; }
    public int AccesosDenegados { get; set; }
    public List<AuditoriaDato> PorDia { get; set; } = new();
    public List<AuditoriaDato> PorModulo { get; set; } = new();
    public List<AuditoriaDato> PorOperacion { get; set; } = new();
    public List<AuditoriaDato> PorResultado { get; set; } = new();
    /// Usuarios con más eventos. El resto queda en <see cref="ConUsuario"/>, que cuenta todos los eventos con usuario.
    public List<AuditoriaDato> PorUsuario { get; set; } = new();
    public int ConUsuario { get; set; }

    /// Todas las operaciones del filtro, sin recortar: la suma es el total de eventos.
    public static List<AuditoriaDato> Operaciones(IEnumerable<(string Accion, int Cantidad)> datos) =>
        datos.OrderByDescending(x => x.Cantidad).ThenBy(x => x.Accion, StringComparer.Ordinal)
            .Select(x => new AuditoriaDato(CatalogoAuditoria.Describir(x.Accion).Etiqueta, x.Cantidad)).ToList();

    /// Porciones de la torta, iguales en la pantalla y en el PDF: las cinco categorías mayores y «Otros» hasta completar el total.
    /// El total se indica cuando la lista llega recortada.
    public static List<ReportePorcion> Porciones(IEnumerable<AuditoriaDato> datos, int? total = null)
    {
        var principales = datos.OrderByDescending(d => d.Cantidad).ToList();
        var completo = Math.Max(total ?? 0, principales.Sum(d => d.Cantidad));
        if (principales.Count > 5) principales = principales.Take(5).ToList();
        var valores = principales.Select(d => (d.Etiqueta == "Exito" ? "Éxito" : d.Etiqueta, d.Cantidad)).ToList();
        valores.Add(("Otros", completo - principales.Sum(d => d.Cantidad)));
        return ReporteGraficos.Porciones(valores); // omite «Otros» si no queda resto
    }
}

public sealed class AuditoriaExportacion
{
    public const int LimiteFilas = 5000;
    public AuditoriaFiltroViewModel Filtro { get; set; } = new();
    public AuditoriaResumen Resumen { get; set; } = new();
    public List<AuditoriaConsultaViewModel> Registros { get; set; } = new();
    public bool Truncada => Resumen.Total > Registros.Count;
}

public sealed partial class AuditoriaService
{
    public async Task<ServiceResult<AuditoriaResumen>> ResumenAsync(int usuarioId, AuditoriaFiltroViewModel filtro)
    {
        if (!await _permisos.TienePermisoAsync(usuarioId, "AUDITORIA_VER"))
            return ServiceResult<AuditoriaResumen>.Error("Acceso denegado.");
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(filtro,
            new System.ComponentModel.DataAnnotations.ValidationContext(filtro), new List<System.ComponentModel.DataAnnotations.ValidationResult>(), true))
            return ServiceResult<AuditoriaResumen>.Error("Filtros inválidos.");
        var q = Filtrar(_context.Auditorias.AsNoTracking(), filtro);
        var r = new AuditoriaResumen { Total = await q.CountAsync() };
        var porAccion = await q.GroupBy(a => a.Accion).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        r.LoginExitosos = porAccion.Where(x => x.Key == "LOGIN_EXITOSO").Sum(x => x.N);
        r.LoginFallidos = porAccion.Where(x => x.Key == "LOGIN_FALLIDO").Sum(x => x.N);
        r.AccesosDenegados = porAccion.Where(x => x.Key == "ACCESO_DENEGADO").Sum(x => x.N);
        r.PorOperacion = AuditoriaResumen.Operaciones(porAccion.Select(x => (x.Key, x.N)));
        r.PorModulo = porAccion.GroupBy(x => CatalogoAuditoria.Describir(x.Key).Modulo)
            .Select(g => new AuditoriaDato(g.Key, g.Sum(x => x.N))).OrderByDescending(x => x.Cantidad).ThenBy(x => x.Etiqueta).ToList();
        r.PorResultado = (await q.GroupBy(a => a.Resultado).Select(g => new { g.Key, N = g.Count() }).ToListAsync())
            .Select(x => new AuditoriaDato(x.Key ?? "No informado", x.N)).OrderByDescending(x => x.Cantidad).ToList();
        var dias = await q.GroupBy(a => (a.FechaUtc ?? a.Fecha).Date).Select(g => new { Dia = g.Key, N = g.Count() })
            .OrderByDescending(x => x.Dia).Take(31).ToListAsync();
        r.PorDia = dias.OrderBy(x => x.Dia).Select(x => new AuditoriaDato(x.Dia.ToString("dd/MM"), x.N)).ToList();
        r.ConUsuario = await q.CountAsync(a => a.UsuarioId != null);
        var usuarios = await q.Where(a => a.UsuarioId != null).GroupBy(a => a.UsuarioId).Select(g => new { Id = g.Key, N = g.Count() })
            .OrderByDescending(x => x.N).ThenBy(x => x.Id).Take(8).ToListAsync();
        var ids = usuarios.Select(x => x.Id).ToList();
        var nombres = await _context.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username);
        r.PorUsuario = usuarios.Select(x => new AuditoriaDato((x.Id.HasValue ? nombres.GetValueOrDefault(x.Id.Value) : null) ?? $"#{x.Id}", x.N)).ToList();
        return ServiceResult<AuditoriaResumen>.Ok(r);
    }

    /// Datos del archivo exportado: mismo filtro que la pantalla, tope de filas y el mismo control de acceso.
    /// Los indicadores, los gráficos y las filas salen de UNA misma vista del conjunto filtrado. No se usa un Id máximo (las
    /// transacciones reservan identificadores y confirman en otro orden: un evento con Id menor puede confirmarse después) ni
    /// un aislamiento que bloquee a quienes auditan. Como la auditoría sólo se agrega, basta comprobar que la huella
    /// (cantidad, Id máximo) del conjunto filtrado sea la misma antes y después de leer todo; si no, se vuelve a leer.
    public async Task<ServiceResult<AuditoriaExportacion>> ExportarAsync(int usuarioId, AuditoriaFiltroViewModel filtro)
    {
        for (var intento = 0; intento < 5; intento++)
        {
            var antes = await HuellaAsync(filtro);
            var resumen = await ResumenAsync(usuarioId, filtro);
            if (!resumen.Exitoso) return ServiceResult<AuditoriaExportacion>.Error(resumen.Mensaje);
            var filas = await Proyectar(Filtrar(_context.Auditorias.AsNoTracking(), filtro)
                .OrderByDescending(a => a.FechaUtc ?? a.Fecha).ThenByDescending(a => a.Id).Take(AuditoriaExportacion.LimiteFilas)).ToListAsync();
            if (antes == await HuellaAsync(filtro))
            {
                await CompletarNombresDePersonasAsync(filas); // una sola consulta para todo el archivo
                return ServiceResult<AuditoriaExportacion>.Ok(new() { Filtro = filtro, Resumen = resumen.Data!, Registros = filas });
            }
            // Hubo escrituras concurrentes en el conjunto filtrado: se vuelve a leer.
        }
        return ServiceResult<AuditoriaExportacion>.Error("La auditoría cambió mientras se preparaba el archivo. Intente nuevamente.");
    }

    private async Task<(int Cantidad, int IdMaximo)> HuellaAsync(AuditoriaFiltroViewModel filtro)
    {
        var h = await Filtrar(_context.Auditorias.AsNoTracking(), filtro).GroupBy(_ => 1)
            .Select(g => new { N = g.Count(), M = g.Max(a => a.Id) }).FirstOrDefaultAsync();
        return h == null ? (0, 0) : (h.N, h.M);
    }
}
