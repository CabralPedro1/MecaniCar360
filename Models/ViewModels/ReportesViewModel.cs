using System.ComponentModel.DataAnnotations;
using MecaniCar360.Models.Enums;
namespace MecaniCar360.Models.ViewModels;

public sealed class ReporteFiltro : IValidatableObject
{
    [Required, DataType(DataType.Date)] public DateTime? Desde { get; set; }
    [Required, DataType(DataType.Date)] public DateTime? Hasta { get; set; }
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!Desde.HasValue || !Hasta.HasValue) yield break;
        if (Desde.Value.Date > Hasta.Value.Date) yield return new("Desde no puede superar Hasta.");
        if ((Hasta.Value.Date - Desde.Value.Date).TotalDays > 366) yield return new("El período máximo es 367 días inclusive.");
        if (Hasta.Value.Date == DateTime.MaxValue.Date) yield return new("Fecha fuera del rango admitido.");
    }
}
public sealed class ReportesViewModel
{
    public ReporteFiltro Filtro { get; set; } = new();
    public int Ingresadas { get; set; }
    public int Finalizadas { get; set; }
    public int Entregadas { get; set; }
    public int EnReparacion { get; set; }
    public int Rechazadas { get; set; }
    public decimal PorcentajeFinalizadas => Ingresadas == 0 ? 0 : 100m * Finalizadas / Ingresadas;
    public decimal PorcentajeEntregadas => Ingresadas == 0 ? 0 : 100m * Entregadas / Ingresadas;
    public List<ReporteEstado> Estados { get; set; } = new();
    public int Facturas { get; set; }
    public decimal Facturado { get; set; }
    public decimal Cobrado { get; set; }
    public decimal Saldo { get; set; }
    public List<ReporteConcepto> Conceptos { get; set; } = new();
    // Indicadores ampliados. Todos arrancan vacíos: un modelo sin estos datos sigue siendo válido.
    public List<ReporteMes> Meses { get; set; } = new();
    public List<ReporteMecanico> Mecanicos { get; set; } = new();
    public int OrdenesConFinalizacion { get; set; }
    public decimal? PromedioReparacionDias { get; set; }
    public List<ReporteRepuesto> RepuestosUsados { get; set; } = new();
    public List<ReporteStockCritico> StockCritico { get; set; } = new();
    public int TotalStockCritico { get; set; }
    public List<ReporteTurnoEstado> Turnos { get; set; } = new();
    public ReporteAnterior? Anterior { get; set; }
    public string Resumen => $"Se registraron {Ingresadas} órdenes en el período; a la fecha de consulta, {Finalizadas} tienen finalización registrada y {Entregadas} están entregadas.";
}
public sealed record ReporteEstado(EstadoOrden Estado, int Cantidad);
public sealed record ReporteConcepto(string Descripcion, int Cantidad, decimal Importe)
{
    public decimal Porcentaje { get; set; }
}
public sealed record ReporteMes(DateTime Mes, int Ordenes, decimal Facturado);
public sealed record ReporteMecanico(string Nombre, int Ordenes, int Facturas, decimal Facturado);
public sealed record ReporteRepuesto(string Nombre, long Cantidad);
public sealed record ReporteStockCritico(string Nombre, int Stock, int Minimo);
public sealed record ReporteTurnoEstado(EstadoTurno Estado, int Cantidad);
/// Mismos indicadores del período inmediatamente anterior, de igual duración.
public sealed record ReporteAnterior(DateTime Desde, DateTime Hasta, int Ingresadas, int Entregadas, int Facturas, decimal Facturado, decimal Cobrado);
/// Una porción de un gráfico de torta, ya con color y porcentaje calculados.
public sealed record ReportePorcion(string Etiqueta, int Valor, string Color, double Porcentaje);
public sealed record ReporteTorta(string Id, string Titulo, List<ReportePorcion> Porciones);
public sealed record ReporteBarra(string Etiqueta, decimal Valor, string Texto);
public sealed record ReporteSerie(string Id, string Titulo, string Color, List<ReporteBarra> Barras);
