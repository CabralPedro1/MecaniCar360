namespace MecaniCar360.Models;

public sealed class ConfiguracionRecepcion
{
    public int Id { get; set; } = 1;
    public int CupoDiario { get; set; } = 24;
    public int ToleranciaMinutos { get; set; } = 30;
    // Acota cuánto tiempo se sostiene el precio de un servicio ya reservado.
    public int DiasMaximosReserva { get; set; } = 30;
    // Meses sin visitas tras los que se invita al cliente a volver; 0 lo desactiva.
    public int MesesSinVolver { get; set; } = 6;
    // Las fechas de Turno existentes usan hora local, no UTC.
    public string ZonaHoraria { get; set; } = "Argentina Standard Time";
}

public sealed class CupoRecepcionFecha
{
    public DateTime Fecha { get; set; }
    public int Cupo { get; set; }
}
