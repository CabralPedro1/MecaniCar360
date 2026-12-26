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

    /// Trabajo que motiva el turno: el servicio elegido o, si no hay, el tipo de turno.
    public static string Trabajo(string? servicio, TipoTurno tipo) => !string.IsNullOrWhiteSpace(servicio) ? servicio
        : tipo == TipoTurno.Diagnostico ? "Diagnóstico" : tipo.ToString();
}
