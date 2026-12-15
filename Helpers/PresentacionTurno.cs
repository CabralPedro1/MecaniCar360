using MecaniCar360.Models.Enums;
namespace MecaniCar360.Helpers;
public static class PresentacionTurno
{
    public static string Estado(EstadoTurno estado) => estado switch {
        EstadoTurno.Finalizado => "Recepcionado",
        EstadoTurno.ClienteAusente => "Cliente ausente",
        EstadoTurno.Confirmado or EstadoTurno.Cancelado => estado.ToString(),
        _ => "Estado histórico retirado"
    };
}
