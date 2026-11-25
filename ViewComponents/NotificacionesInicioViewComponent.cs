using System.Security.Claims;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc;
namespace MecaniCar360.ViewComponents;

public sealed class NotificacionesInicioViewComponent(INotificacionesInicio servicio,
    ILogger<NotificacionesInicioViewComponent> logger) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (User.Identity?.IsAuthenticated != true ||
            !int.TryParse(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || actor <= 0)
            return View(new NotificacionesInicioModelo([], "No tiene acceso a las notificaciones."));
        try
        {
            var r = await servicio.ObtenerAsync(actor);
            return View(r.Exitoso && r.Data != null
                ? new NotificacionesInicioModelo(r.Data.OrderByDescending(n => n.Fecha).ThenByDescending(n => n.Id).Take(5).ToList())
                : new NotificacionesInicioModelo([], "No tiene acceso a las notificaciones."));
        }
        catch (Exception ex)
        {
            logger.LogWarning("No se pudieron cargar las notificaciones del inicio. Tipo: {Tipo}", ex.GetType().Name);
            return View(new NotificacionesInicioModelo([], "No se pudieron cargar las notificaciones. Intente nuevamente más tarde."));
        }
    }
}
