using System.ComponentModel.DataAnnotations;
namespace MecaniCar360.Models.ViewModels;
public sealed class ConfiguracionAgendaViewModel
{
    [Range(0, int.MaxValue)] public int CupoDiario { get; set; } = 24;
    [Range(0, 1440)] public int ToleranciaMinutos { get; set; } = 30;
    [Range(1, 365)] public int DiasMaximosReserva { get; set; } = 30;
    [Range(0, 24)] public int MesesSinVolver { get; set; } = 6;
    public DateTime Fecha { get; set; } = DateTime.Today;
    [Range(0, int.MaxValue)] public int CupoFecha { get; set; }
    public int Ocupados { get; set; }
    public int Presentes { get; set; }
    public int Pendientes { get; set; }
    public int Finalizados { get; set; }
    public int Rechazados { get; set; }
    public List<CupoRecepcionFecha> Excepciones { get; set; } = new();
}
