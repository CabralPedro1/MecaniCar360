using System.ComponentModel.DataAnnotations;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed partial class AuditoriaService
{
    internal static IQueryable<SesionAuditoria> FiltrarSesiones(IQueryable<SesionAuditoria> query, SesionAuditoriaFiltro f)
    {
        if (f.UsuarioId.HasValue) query = query.Where(s => s.UsuarioId == f.UsuarioId);
        if (f.Desde.HasValue) { var inicio = f.Desde.Value.Date; query = query.Where(s => s.InicioUtc >= inicio); }
        if (f.Hasta.HasValue && f.Hasta.Value.Date < DateTime.MaxValue.Date)
        { var fin = f.Hasta.Value.Date.AddDays(1); query = query.Where(s => s.InicioUtc < fin); }
        if (f.Estado == "SinCierre") query = query.Where(s => s.CierreUtc == null);
        if (f.Estado == "Cerrada") query = query.Where(s => s.CierreUtc != null);
        if (!string.IsNullOrWhiteSpace(f.Accion)) { var accion = f.Accion.Trim(); query = query.Where(s => s.Eventos.Any(a => a.Accion == accion)); }
        return query;
    }
    private static IQueryable<SesionAuditoriaConsulta> ProyectarSesiones(IQueryable<SesionAuditoria> query) =>
        query.Select(s => new SesionAuditoriaConsulta { Id = s.Id, UsuarioId = s.UsuarioId, Usuario = s.Usuario.Username,
            RolesInicio = s.RolesInicio, InicioUtc = s.InicioUtc, CierreUtc = s.CierreUtc, MotivoCierre = s.MotivoCierre });

    public async Task<ServiceResult<SesionesAuditoriaPagina>> SesionesAsync(int actor, SesionAuditoriaFiltro filtro)
    {
        if (!await _permisos.TienePermisoAsync(actor, "AUDITORIA_VER")) return ServiceResult<SesionesAuditoriaPagina>.Error("Acceso denegado.");
        if (!Validator.TryValidateObject(filtro, new ValidationContext(filtro), new List<ValidationResult>(), true))
            return ServiceResult<SesionesAuditoriaPagina>.Error("Filtros inválidos.");
        var query = FiltrarSesiones(_context.SesionesAuditoria.AsNoTracking(), filtro);
        var total = await query.CountAsync();
        filtro.Pagina = Math.Clamp(filtro.Pagina, 1, Math.Max(1, (int)Math.Ceiling(total / 25d)));
        var rows = await ProyectarSesiones(query.OrderByDescending(s => s.InicioUtc).ThenByDescending(s => s.Id)
            .Skip((filtro.Pagina - 1) * 25).Take(25)).ToListAsync();
        return ServiceResult<SesionesAuditoriaPagina>.Ok(new() { Filtro = filtro, Total = total, Sesiones = rows });
    }
    public async Task<ServiceResult<SesionAuditoriaDetalle>> SesionAsync(int actor, Guid id, int pagina)
    {
        if (!await _permisos.TienePermisoAsync(actor, "AUDITORIA_VER")) return ServiceResult<SesionAuditoriaDetalle>.Error("Acceso denegado.");
        var sesion = await ProyectarSesiones(_context.SesionesAuditoria.AsNoTracking().Where(s => s.Id == id)).SingleOrDefaultAsync();
        if (sesion == null) return new() { Exitoso = true };
        var query = _context.Auditorias.AsNoTracking().Where(a => a.SesionAuditoriaId == id);
        var total = await query.CountAsync();
        pagina = Math.Clamp(pagina, 1, Math.Max(1, (int)Math.Ceiling(total / 25d)));
        var rows = await Proyectar(query.OrderBy(a => a.FechaUtc).ThenBy(a => a.Id).Skip((pagina - 1) * 25).Take(25)).ToListAsync();
        return ServiceResult<SesionAuditoriaDetalle>.Ok(new() { Sesion = sesion, Eventos = rows, Total = total, Pagina = pagina });
    }
}
