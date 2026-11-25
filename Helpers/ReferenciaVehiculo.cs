namespace MecaniCar360.Helpers;

public static class ReferenciaVehiculo
{
    public static string DescripcionRecepcion(MecaniCar360.Models.Vehiculo vehiculo) =>
        $"{vehiculo.MarcaVisible} {vehiculo.ModeloVisible} {vehiculo.Anio}".Trim();

    public static bool EsValida(int? marcaId, int? modeloId, string? marcaManual, string? modeloManual)
    {
        if (marcaId is <= 0 || modeloId is <= 0 || marcaManual?.Length > 100 || modeloManual?.Length > 100) return false;
        var marca = !string.IsNullOrWhiteSpace(marcaManual);
        var modelo = !string.IsNullOrWhiteSpace(modeloManual);
        return marcaId.HasValue
            ? !marca && (modeloId.HasValue ? !modelo : modelo)
            : marca && !modeloId.HasValue && modelo;
    }
}
