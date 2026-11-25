using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
namespace MecaniCar360.Services;

// Adaptador de lectura: la autorización y el destinatario los resuelve el servicio existente.
public interface INotificacionesInicio
{
    Task<ServiceResult<List<Notificacion>>> ObtenerAsync(int usuarioId);
}
public sealed class NotificacionesInicio(NotificacionService servicio) : INotificacionesInicio
{
    public Task<ServiceResult<List<Notificacion>>> ObtenerAsync(int usuarioId) => servicio.ObtenerPorPersonaAsync(usuarioId);
}
public sealed record NotificacionesInicioModelo(IReadOnlyList<Notificacion> Avisos, string? Error = null);
