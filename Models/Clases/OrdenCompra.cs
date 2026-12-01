using MecaniCar360.Models.Enums;

namespace MecaniCar360.Models;

/// Orden de compra a proveedor. Requerimiento R07 del documento de alcance.
/// Al confirmarse genera el lote y el movimiento de ingreso que actualizan el stock.
public class OrdenCompra
{
    public int Id { get; set; }

    /// Numeración correlativa propia del comprobante (00001, 00002, ...).
    public required string Numero { get; set; }

    public TipoDocumentoCompra TipoDocumento { get; set; }

    public EstadoOrdenCompra Estado { get; set; } = EstadoOrdenCompra.Borrador;

    public DateTime Fecha { get; set; } = DateTime.UtcNow;

    public int ProveedorId { get; set; }

    public Proveedor Proveedor { get; set; } = null!;

    public int RegistradaPorUsuarioId { get; set; }

    public Usuario RegistradaPorUsuario { get; set; } = null!;

    public decimal Total { get; set; }

    public string? Observaciones { get; set; }

    public DateTime? FechaConfirmacion { get; set; }

    public List<OrdenCompraItem> Items { get; set; } = new();
}

/// Renglón de la orden: qué repuesto, cuántos y a qué precio se compró.
public class OrdenCompraItem
{
    public int Id { get; set; }

    public int OrdenCompraId { get; set; }

    public OrdenCompra OrdenCompra { get; set; } = null!;

    public int RepuestoId { get; set; }

    public Repuesto Repuesto { get; set; } = null!;

    public int Cantidad { get; set; }

    public decimal PrecioCompra { get; set; }

    /// Precio de venta con el que queda el repuesto tras el ingreso.
    public decimal PrecioVenta { get; set; }

    public decimal Subtotal => Cantidad * PrecioCompra;
}
