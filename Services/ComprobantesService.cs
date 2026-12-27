using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
namespace MecaniCar360.Services;

public sealed record ArchivoPdf(string Nombre, byte[] Contenido);

/// Arma los comprobantes a partir de lo que cada usuario ya puede consultar: no agrega permisos propios.
public class ComprobantesService(FacturaService facturas, PresupuestoService presupuestos, ConfiguracionNegocioService negocio,
    EmailService correo, IConfiguration configuracion, ILogger<ComprobantesService> logger)
{
    public async Task<ServiceResult<ArchivoPdf>> FacturaAsync(int facturaId, int actor, bool propia)
    {
        var r = propia ? await facturas.ObtenerPropiaAsync(facturaId, actor) : await facturas.ObtenerPorIdAsync(facturaId, actor);
        return r.Exitoso ? ServiceResult<ArchivoPdf>.Ok(new($"factura-orden-{r.Data!.OrdenTrabajoId}.pdf", ComprobantePdf.Factura(r.Data, await negocio.ObtenerAsync())))
            : ServiceResult<ArchivoPdf>.Error(r.Mensaje);
    }

    /// La última versión enviada; nunca el borrador que edita el taller.
    public async Task<ServiceResult<ArchivoPdf>> PresupuestoAsync(int ordenId, int actor, bool propio)
    {
        var v = await VersionAsync(ordenId, actor, propio);
        return v.Exitoso ? ServiceResult<ArchivoPdf>.Ok(new($"presupuesto-orden-{ordenId}-v{v.Data!.NumeroVersion}.pdf", ComprobantePdf.Presupuesto(v.Data, await negocio.ObtenerAsync())))
            : ServiceResult<ArchivoPdf>.Error(v.Mensaje);
    }

    public async Task<ServiceResult> EnviarFacturaAsync(int facturaId, int actor)
    {
        var r = await facturas.ObtenerPorIdAsync(facturaId, actor);
        if (!r.Exitoso) return ServiceResult.Error(r.Mensaje);
        if (r.Data!.Estado == Models.Enums.EstadoFactura.Anulada) return ServiceResult.Error("La factura está anulada: no se envía al cliente.");
        return await EnviarAsync(r.Data.OrdenTrabajo.IngresoVehiculo.Turno.Cliente, "Su factura", $"Adjuntamos la factura de la orden #{r.Data.OrdenTrabajoId}.",
            await FacturaAsync(facturaId, actor, false));
    }

    public async Task<ServiceResult> EnviarPresupuestoAsync(int ordenId, int actor)
    {
        var v = await VersionAsync(ordenId, actor, false);
        if (!v.Exitoso) return ServiceResult.Error(v.Mensaje);
        return await EnviarAsync(v.Data!.Presupuesto.OrdenTrabajo.IngresoVehiculo.Turno.Cliente, "Su presupuesto",
            $"Adjuntamos el presupuesto de la orden #{ordenId}. Para aprobarlo o rechazarlo, ingrese al portal.", await PresupuestoAsync(ordenId, actor, false));
    }

    private async Task<ServiceResult<PresupuestoVersion>> VersionAsync(int ordenId, int actor, bool propio)
    {
        if (propio) return await presupuestos.ObtenerPropioAsync(ordenId, actor);
        var p = await presupuestos.ObtenerAsync(ordenId, actor);
        if (!p.Exitoso) return ServiceResult<PresupuestoVersion>.Error(p.Mensaje);
        var ultima = p.Data!.Versiones.MaxBy(v => v.NumeroVersion);
        if (ultima == null) return ServiceResult<PresupuestoVersion>.Error("Todavía no se envió ninguna versión del presupuesto.");
        ultima.Presupuesto = p.Data;
        return ServiceResult<PresupuestoVersion>.Ok(ultima);
    }

    private async Task<ServiceResult> EnviarAsync(Persona cliente, string titulo, string texto, ServiceResult<ArchivoPdf> archivo)
    {
        if (!archivo.Exitoso) return ServiceResult.Error(archivo.Mensaje);
        if (string.IsNullOrWhiteSpace(cliente.Email)) return ServiceResult.Error("El cliente no tiene un correo cargado.");
        try
        {
            var mensaje = PlantillaCorreo.Construir(titulo, cliente.Nombre, [texto], UsuarioService.IngresoBoton(configuracion));
            await correo.EnviarConAdjuntoAsync(cliente.Email, $"{titulo} — MecaniCar360", mensaje, archivo.Data!.Nombre, archivo.Data.Contenido).WaitAsync(TimeSpan.FromSeconds(30));
            return ServiceResult.Ok($"Enviado a {cliente.Email}.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo enviar un comprobante por correo.");
            return ServiceResult.Error("No se pudo enviar el correo. Descargue el PDF e inténtelo más tarde.");
        }
    }
}
