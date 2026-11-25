using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
namespace MecaniCar360.Helpers;

public sealed record IndicadorOrden(string? Color, int? Dias, DateTime? Desde, bool Terminal = false);
public static class SemaforoOrden
{
    // Las transiciones existentes guardan DateTime.Now (hora civil local, sin offset en SQL).
    public static IndicadorOrden Calcular(OrdenTrabajo orden, DateTimeOffset ahora, TimeZoneInfo zona)
    {
        if (orden.EstadoActual is EstadoOrden.Finalizado or EstadoOrden.Rechazado or EstadoOrden.Entregado)
            return new(null, null, null, true);
        var desconocido = new IndicadorOrden(null, null, null);
        if (!Enum.IsDefined(orden.EstadoActual)) return desconocido;
        var hoy = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        var historia = orden.HistorialEstados.OrderBy(h => h.Fecha).ThenBy(h => h.Id).ToList();
        if (historia.Count == 0 || historia[0].Estado != EstadoOrden.Pendiente ||
            historia[^1].Estado != orden.EstadoActual || historia.Any(h => !Enum.IsDefined(h.Estado) ||
                h.OrdenTrabajoId != orden.Id || h.Fecha == default || h.Fecha.Kind == DateTimeKind.Utc ||
                h.Fecha < orden.FechaInicio || h.Fecha > hoy)) return desconocido;
        // Empates sin orden inequívoco y fechas que contradicen la secuencia persistida.
        for (int i = 1; i < historia.Count; i++) {
            var a = historia[i - 1]; var b = historia[i];
            if ((a.Id > 0 && b.Id > 0 && b.Id <= a.Id) ||
                (a.Fecha == b.Fecha && a.Estado != b.Estado && (a.Id <= 0 || b.Id <= 0))) return desconocido;
        }
        var inicio = historia.Count - 1;
        while (inicio > 0 && historia[inicio - 1].Estado == orden.EstadoActual) inicio--;
        var desde = historia[inicio].Fecha;
        var dias = (hoy.Date - desde.Date).Days;
        var diagnostico = orden.EstadoActual == EstadoOrden.Diagnostico;
        return new(dias >= (diagnostico ? 3 : 7) ? "Rojo" : dias >= (diagnostico ? 2 : 4) ? "Amarillo" : "Verde", dias, desde);
    }
}
