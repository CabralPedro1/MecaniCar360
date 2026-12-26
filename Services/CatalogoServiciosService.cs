using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

/// Alta, modificación y baja lógica de los servicios que ofrece el taller. Es configuración del negocio:
/// usa la misma patente administrativa que los datos del taller.
public sealed class CatalogoServiciosService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria)
{
    public const decimal PrecioMaximo = 999_999_999.99m;

    public async Task<ServiceResult<List<Servicio>>> ObtenerTodosAsync(int actor) =>
        await permisos.TienePermisoAsync(actor, "NEGOCIO_CONFIGURAR")
            ? ServiceResult<List<Servicio>>.Ok(await context.Servicios.AsNoTracking()
                .OrderByDescending(s => s.Activo).ThenBy(s => s.Nombre).ToListAsync())
            : ServiceResult<List<Servicio>>.Error("Acceso denegado.");

    public async Task<ServiceResult<Servicio>> ObtenerPorIdAsync(int id, int actor)
    {
        if (!await permisos.TienePermisoAsync(actor, "NEGOCIO_CONFIGURAR"))
            return ServiceResult<Servicio>.Error("Acceso denegado.");
        var servicio = await context.Servicios.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        return servicio == null
            ? ServiceResult<Servicio>.Error("Servicio no encontrado.")
            : ServiceResult<Servicio>.Ok(servicio);
    }

    /// Devuelve el mensaje del primer dato inválido, o null si todo es correcto.
    public static string? Validar(ServicioEdicionViewModel datos)
    {
        if (string.IsNullOrWhiteSpace(datos.Nombre) || datos.Nombre.Trim().Length > 120)
            return "Ingrese el nombre del servicio (hasta 120 caracteres).";
        if (datos.Descripcion?.Trim().Length > 300)
            return "La descripción admite hasta 300 caracteres.";
        if (datos.Precio is not { } precio || precio <= 0 || precio > PrecioMaximo || decimal.Round(precio, 2) != precio)
            return "Ingrese un precio mayor que cero, con hasta dos decimales.";
        return null;
    }

    public async Task<ServiceResult> CrearAsync(ServicioEdicionViewModel datos, int actor)
    {
        if (!await permisos.TienePermisoAsync(actor, "NEGOCIO_CONFIGURAR"))
            return ServiceResult.Error("Acceso denegado.");
        if (Validar(datos) is { } error) return ServiceResult.Error(error);

        return await EjecutarAsync(async () =>
        {
            if (await ExisteNombreAsync(datos.Nombre)) return ServiceResult.Error("Ya existe un servicio con ese nombre.");
            var nuevo = new Servicio
            {
                Nombre = datos.Nombre.Trim(), Descripcion = Texto(datos.Descripcion), Precio = datos.Precio!.Value
            };
            context.Servicios.Add(nuevo);
            await context.SaveChangesAsync();
            auditoria.RegistrarOperacion("SERVICIO_CREADO", "Servicio", nuevo.Id, actor, $"«{nuevo.Nombre}»: precio {Dinero(nuevo.Precio)}.");
            return ServiceResult.Ok("Servicio creado correctamente.");
        });
    }

    public async Task<ServiceResult> EditarAsync(ServicioEdicionViewModel datos, int actor)
    {
        if (!await permisos.TienePermisoAsync(actor, "NEGOCIO_CONFIGURAR"))
            return ServiceResult.Error("Acceso denegado.");
        if (Validar(datos) is { } error) return ServiceResult.Error(error);

        return await EjecutarAsync(async () =>
        {
            var servicio = await context.Servicios.FirstOrDefaultAsync(s => s.Id == datos.Id);
            if (servicio == null) return ServiceResult.Error("Servicio no encontrado.");
            if (await ExisteNombreAsync(datos.Nombre, datos.Id)) return ServiceResult.Error("Ya existe otro servicio con ese nombre.");
            var anterior = new Servicio { Nombre = servicio.Nombre, Descripcion = servicio.Descripcion, Precio = servicio.Precio };
            servicio.Nombre = datos.Nombre.Trim();
            servicio.Descripcion = Texto(datos.Descripcion);
            servicio.Precio = datos.Precio!.Value;
            if (DescribirCambios(anterior, servicio) is not { } cambios) return ServiceResult.Ok("No había cambios para guardar.");
            auditoria.RegistrarOperacion("SERVICIO_MODIFICADO", "Servicio", servicio.Id, actor, cambios);
            return ServiceResult.Ok("Servicio actualizado. Los turnos ya reservados conservan su precio.");
        });
    }

    public async Task<ServiceResult> CambiarEstadoAsync(int id, int actor)
    {
        if (!await permisos.TienePermisoAsync(actor, "NEGOCIO_CONFIGURAR"))
            return ServiceResult.Error("Acceso denegado.");

        return await EjecutarAsync(async () =>
        {
            var servicio = await context.Servicios.FirstOrDefaultAsync(s => s.Id == id);
            if (servicio == null) return ServiceResult.Error("Servicio no encontrado.");
            servicio.Activo = !servicio.Activo;
            auditoria.RegistrarOperacion(servicio.Activo ? "SERVICIO_ACTIVADO" : "SERVICIO_DESACTIVADO", "Servicio", servicio.Id, actor, $"«{servicio.Nombre}».");
            return ServiceResult.Ok(servicio.Activo ? "Servicio activado." : "Servicio desactivado: ya no se ofrece en turnos nuevos.");
        });
    }

    /// Valores anteriores y nuevos para la auditoría, o null si no cambió nada.
    public static string? DescribirCambios(Servicio antes, Servicio ahora)
    {
        var cambios = new List<string>();
        if (antes.Precio != ahora.Precio) cambios.Add($"precio {Dinero(antes.Precio)} → {Dinero(ahora.Precio)}");
        if (antes.Nombre != ahora.Nombre) cambios.Add($"nombre «{antes.Nombre}» → «{ahora.Nombre}»");
        if (antes.Descripcion != ahora.Descripcion) cambios.Add($"descripción «{antes.Descripcion ?? "sin descripción"}» → «{ahora.Descripcion ?? "sin descripción"}»");
        return cambios.Count == 0 ? null : $"«{ahora.Nombre}»: {string.Join("; ", cambios)}.";
    }

    private static string Dinero(decimal valor) => "$ " + valor.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("es-AR"));

    private static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null)
    {
        var clave = nombre.Trim().ToUpper();
        return context.Servicios.AnyAsync(s => s.Nombre.ToUpper() == clave && (!excluirId.HasValue || s.Id != excluirId.Value));
    }

    private async Task<ServiceResult> EjecutarAsync(Func<Task<ServiceResult>> accion)
    {
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var resultado = await accion();
            if (!resultado.Exitoso)
            {
                await tx.RollbackAsync();
                context.ChangeTracker.Clear();
                return resultado;
            }
            await context.SaveChangesAsync();
            await tx.CommitAsync();
            return resultado;
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            context.ChangeTracker.Clear();
            if (Conflicto(ex)) return ServiceResult.Error("Conflicto de datos o concurrencia. Actualice antes de reintentar.");
            throw;
        }
    }

    private static bool Conflicto(Exception ex) =>
        ex is SqlException { Number: 1205 or 1222 or 2601 or 2627 } ||
        ex.InnerException != null && Conflicto(ex.InnerException);
}
