using MecaniCar360.Models.Enums;
namespace MecaniCar360.Helpers;
public static class PresentacionOrden
{
    public static string Estado(EstadoOrden estado) => estado switch {
        EstadoOrden.Diagnostico => "Diagnóstico",
        EstadoOrden.EsperandoAprobacion => "Esperando aprobación",
        EstadoOrden.EnReparacion => "En reparación",
        _ => estado.ToString()
    };
}
