using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models
{
    public class Repuesto
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(30)]
        public required string SKU { get; set; }

        [Required]
        [MaxLength(150)]
        public required string Nombre { get; set; }

        [MaxLength(100)]
        public string? Marca { get; set; }

        [MaxLength(100)]
        public string? Modelo { get; set; }

        [MaxLength(300)]
        public string? Compatibilidad { get; set; }

        [Required]
        public decimal PrecioVenta { get; set; }

        /// R06: clasificación del repuesto.
        public int? CategoriaId { get; set; }

        public Categoria? Categoria { get; set; }

        public int StockActual { get; set; }

        public int StockMinimo { get; set; }

        public bool Activo { get; set; } = true;

        /// Material recuperable: puede reintegrarse al inventario aunque se haya retirado de un vehículo. Si es falso
        /// (consumible de un solo uso o material no recuperable), sólo vuelve al inventario lo que no se utilizó.
        public bool Recuperable { get; set; }

        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

        public List<ProveedorRepuesto> Proveedores { get; set; } = new();

        public List<MovimientoStock> Movimientos { get; set; } = new();
        public ICollection<LoteRepuesto> Lotes { get; set; } = new List<LoteRepuesto>();

        public List<PresupuestoItem> PresupuestoItems { get; set; } = new();
    }

    public class Proveedor
    {
        public int Id { get; set; }

        public required string Nombre { get; set; }

        public string? Apellido { get; set; }

        public string? Telefono { get; set; }

        public string? Email { get; set; }

        public DateTime FechaCreacion { get; set; }

        public bool Activo { get; set; } = true;

        public List<ProveedorRepuesto> Repuestos { get; set; } = new();
    }

    public class ProveedorRepuesto
    {
        public int Id { get; set; }

        [Required]
        public int ProveedorId { get; set; }
        public Proveedor Proveedor { get; set; } = null!;

        [Required]
        public int RepuestoId { get; set; }
        public Repuesto Repuesto { get; set; } = null!;

        [Required]
        public decimal PrecioCompraActual { get; set; }

        [MaxLength(50)]
        public string? CodigoProveedor { get; set; }

        public bool Principal { get; set; } = false;
        public bool Activo { get; set; } = true;
        public DateTime? FechaBaja { get; set; }
        public ICollection<LoteRepuesto> Lotes { get; set; } = new List<LoteRepuesto>();
    }
}
