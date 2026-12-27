using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Data
{
    public class MecaniCarContext : DbContext
    {
        public MecaniCarContext(DbContextOptions<MecaniCarContext> options, Services.EstadoIntegridad? estadoIntegridad = null)
            : base(options)
        {
            EstadoIntegridad = estadoIntegridad;
        }

        internal Services.EstadoIntegridad? EstadoIntegridad { get; }
        internal bool IntegridadFallida { get; set; }
        public DbSet<OperacionStockIdempotente> OperacionesStockIdempotentes { get; set; }
        public DbSet<DigitoVerificadorVertical> DigitosVerificadoresVerticales { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
            optionsBuilder.AddInterceptors(Integridad.IntegridadTransactionInterceptor.Instancia);
        }

        public override int SaveChanges() => SaveChanges(true);
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            NormalizarDnis();
            return Integridad.CoordinadorIntegridad.GuardarAsync(this,
                () => Task.FromResult(base.SaveChanges(false)), acceptAllChangesOnSuccess, CancellationToken.None).GetAwaiter().GetResult();
        }
        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => SaveChangesAsync(true, cancellationToken);
        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            NormalizarDnis();
            return Integridad.CoordinadorIntegridad.GuardarAsync(this,
                () => base.SaveChangesAsync(false, cancellationToken), acceptAllChangesOnSuccess, cancellationToken);
        }

        private void NormalizarDnis()
        {
            foreach (var e in ChangeTracker.Entries<Persona>())
                if (e.State == EntityState.Added || (e.State == EntityState.Modified && e.Property(p => p.Dni).IsModified))
                {
                    if (e.Entity.Dni == null) continue;
                    e.Entity.Dni = Helpers.DniPersona.Normalizar(e.Entity.Dni)
                        ?? throw new System.ComponentModel.DataAnnotations.ValidationException("DNI no valido.");
                }
        }

        // =============================
        // PERSONAS Y SEGURIDAD
        // =============================

        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<InvitacionCliente> InvitacionesCliente { get; set; }
        public DbSet<AutorregistroCliente> AutorregistrosCliente { get; set; }
        public DbSet<EnlacePasswordCliente> EnlacesPasswordCliente { get; set; }
        public DbSet<Persona> Personas { get; set; }
        public DbSet<Rol> Roles { get; set; }
        public DbSet<PersonaRol> PersonaRoles { get; set; }

        public DbSet<PersonaPatente> PersonaPatentes { get; set; }

        public DbSet<Familia> Familias { get; set; }

        public DbSet<Patente> Patentes { get; set; }

        public DbSet<FamiliaPatente> FamiliaPatentes { get; set; }

        public DbSet<RolFamilia> RolFamilias { get; set; }

        // =============================
        // VEHÍCULOS
        // =============================

        public DbSet<Vehiculo> Vehiculos { get; set; }
        public DbSet<DominioVehicular> DominiosVehiculares { get; set; }

        // =============================
        // MARCAS Y MODELOS
        // =============================

        public DbSet<Marca> Marcas { get; set; }
        public DbSet<Modelo> Modelos { get; set; }

        // =============================
        // TURNOS Y AGENDA
        // =============================

        public DbSet<ConfiguracionRecepcion> ConfiguracionRecepcion { get; set; }
        public DbSet<CupoRecepcionFecha> CuposRecepcionFecha { get; set; }
        public DbSet<Turno> Turnos { get; set; }
        public DbSet<TurnoEstadoHistorial> TurnoEstados { get; set; }


        public DbSet<IngresoVehiculo> IngresosVehiculo { get; set; }

        // =============================
        // ORDEN DE TRABAJO
        // =============================

        public DbSet<OrdenTrabajo> OrdenesTrabajo { get; set; }
        public DbSet<OrdenTrabajoEstadoHistorial> OrdenTrabajoEstados { get; set; }

        // =============================
        // DIAGNÓSTICO
        // =============================

        public DbSet<Diagnostico> Diagnosticos { get; set; }
        public DbSet<DiagnosticoHistorial> DiagnosticoHistoriales { get; set; }

        // =============================
        // PRESUPUESTOS
        // =============================

        public DbSet<Presupuesto> Presupuestos { get; set; }
        public DbSet<PresupuestoVersion> PresupuestoVersiones { get; set; }
        public DbSet<PresupuestoVersionItem> PresupuestoVersionItems { get; set; }
        public DbSet<PresupuestoVersionEvidencia> PresupuestoVersionEvidencias { get; set; }
        public DbSet<DiagnosticoHistorialEvidencia> DiagnosticoHistorialEvidencias { get; set; }
        public DbSet<PresupuestoItem> PresupuestoItems { get; set; }
        public DbSet<PresupuestoHistorial> PresupuestoHistoriales { get; set; }

        // Cierre anticipado de órdenes (sin reparación / reparación cancelada)
        public DbSet<CierreOrden> CierresOrden { get; set; }
        public DbSet<CierreOrdenItem> CierreOrdenItems { get; set; }
        public DbSet<CierreOrdenMaterial> CierreOrdenMateriales { get; set; }

        // =============================
        // FACTURACIÓN Y PAGOS
        // =============================

        public DbSet<Factura> Facturas { get; set; }
        public DbSet<FacturaItem> FacturaItems { get; set; }
        public DbSet<Pago> Pagos { get; set; }
        public DbSet<CierreCaja> CierresCaja { get; set; }
        public DbSet<RecordatorioCliente> RecordatoriosCliente { get; set; }
        public DbSet<AnulacionCobro> AnulacionesCobro { get; set; }

        // =============================
        // STOCK
        // =============================

        public DbSet<Repuesto> Repuestos { get; set; }
        public DbSet<RepuestoModeloCompatible> RepuestoModelosCompatibles { get; set; }
        public DbSet<Proveedor> Proveedores { get; set; }

        public DbSet<Categoria> Categorias { get; set; }

        public DbSet<ConfiguracionNegocio> ConfiguracionNegocio { get; set; }

        public DbSet<Servicio> Servicios { get; set; }

        public DbSet<OrdenCompra> OrdenesCompra { get; set; }

        public DbSet<OrdenCompraItem> OrdenCompraItems { get; set; }
        public DbSet<ProveedorRepuesto> ProveedorRepuestos { get; set; }
        public DbSet<MovimientoStock> MovimientosStock { get; set; }
        public DbSet<LoteRepuesto> LotesRepuesto { get; set; }
        public DbSet<MovimientoStockLote> MovimientosStockLote { get; set; }


        // =============================
        // CALIFICACIONES Y EVIDENCIAS
        // =============================

        public DbSet<CalificacionTrabajo> Calificaciones { get; set; }
        public DbSet<EvidenciaTrabajo> Evidencias { get; set; }

        // =============================
        // AUDITORÍA Y NOTIFICACIONES
        // =============================

        public DbSet<Auditoria> Auditorias { get; set; }
        public DbSet<SesionAuditoria> SesionesAuditoria { get; set; }
        public DbSet<IntentoAcceso> IntentosAcceso { get; set; }
        public DbSet<CambioEmailCliente> CambiosEmailCliente { get; set; }
        public DbSet<Notificacion> Notificaciones { get; set; }

        // =============================
        // GARANTÍAS
        // =============================

        public DbSet<Garantia> Garantias { get; set; }
        public DbSet<GarantiaItem> GarantiaItems { get; set; }


        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            // Tipos monetarios históricos explícitos, sin reducir rango ni escala.
            // DescuentoValor admite porcentaje o importe fijo: conserva el rango monetario.
            modelBuilder.Entity<Factura>().Property(x => x.Total).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Factura>().Property(x => x.Subtotal).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Factura>().Property(x => x.DescuentoValor).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Factura>().Property(x => x.MontoDescuento).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<FacturaItem>().Property(x => x.PrecioUnitario).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<OrdenCompra>().Property(x => x.Total).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<OrdenCompraItem>().Property(x => x.PrecioCompra).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<OrdenCompraItem>().Property(x => x.PrecioVenta).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<OrdenTrabajo>().Property(x => x.CostoDiagnostico).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Pago>().Property(x => x.Monto).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Pago>().Property(x => x.PagaCon).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Pago>().Property(x => x.Cambio).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Presupuesto>().Property(x => x.Total).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<PresupuestoItem>().Property(x => x.PrecioUnitario).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<PresupuestoHistorial>().Property(x => x.TotalAnterior).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Repuesto>().Property(x => x.PrecioVenta).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<ProveedorRepuesto>().Property(x => x.PrecioCompraActual).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<OperacionStockIdempotente>(e =>
            {
                e.ToTable("OperacionesStockIdempotentes", t =>
                {
                    t.HasCheckConstraint("CK_OperacionStock_Tipo", "[TipoOperacion] IN ('Ingreso','Salida','Ajuste')");
                    t.HasCheckConstraint("CK_OperacionStock_Clave", "[Clave] <> '00000000-0000-0000-0000-000000000000'");
                });
                e.HasKey(x => x.Clave);
                e.Property(x => x.Clave).ValueGeneratedNever();
                e.Property(x => x.TipoOperacion).HasMaxLength(10).IsRequired();
                e.Property(x => x.HuellaSolicitud).HasColumnType("binary(32)").IsRequired();
                e.Property(x => x.MensajeResultado).HasMaxLength(500).IsRequired();
                e.HasIndex(x => x.MovimientoStockId).IsUnique();
                e.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.NoAction);
                e.HasOne<MovimientoStock>().WithOne().HasForeignKey<OperacionStockIdempotente>(x => x.MovimientoStockId).OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<EnlacePasswordCliente>(entity =>
            {
                entity.HasOne(e => e.Usuario).WithMany().HasForeignKey(e => e.UsuarioId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TokenHash).IsUnique();
                entity.ToTable("EnlacesPasswordCliente", table => table.HasCheckConstraint("CK_EnlacesPasswordCliente_Vigencia",
                    "[Finalidad] IN (1,2,3) AND [FechaExpiracion] > [FechaCreacion]"));
            });
            Integridad.RegistroEntidadesProtegidas.Configurar(modelBuilder);
            modelBuilder.Entity<Persona>().HasIndex(p => p.Dni).IsUnique().HasFilter("[Dni] IS NOT NULL");

            // Identificadores técnicos del catálogo de seguridad: únicos (la colación de la base es insensible a mayúsculas).
            // RolFamilia y FamiliaPatente ya lo son por su clave primaria compuesta.
            modelBuilder.Entity<Rol>().HasIndex(r => r.Nombre).IsUnique();
            modelBuilder.Entity<Familia>().HasIndex(f => f.Nombre).IsUnique();
            modelBuilder.Entity<Patente>().HasIndex(p => p.Nombre).IsUnique();

            // =============================
            // PERSONA - ROL
            // =============================

            modelBuilder.Entity<PersonaRol>()
                .HasKey(pr => new
                {
                    pr.PersonaId,
                    pr.RolId
                });

            modelBuilder.Entity<PersonaRol>()
                .HasOne(pr => pr.Persona)
                .WithMany(p => p.Roles)
                .HasForeignKey(pr => pr.PersonaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PersonaRol>()
                .HasOne(pr => pr.Rol)
                .WithMany(r => r.Personas)
                .HasForeignKey(pr => pr.RolId)
                .OnDelete(DeleteBehavior.Restrict);


            // =============================
            // PERSONA - PATENTE (excepciones individuales)
            // =============================

            modelBuilder.Entity<PersonaPatente>(e =>
            {
                e.HasKey(x => new { x.PersonaId, x.PatenteId });
                e.HasOne(x => x.Persona).WithMany().HasForeignKey(x => x.PersonaId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Patente).WithMany().HasForeignKey(x => x.PatenteId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.OtorgadoPorUsuario).WithMany().HasForeignKey(x => x.OtorgadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
                e.Property(x => x.Efecto).HasConversion<byte>();
                e.Property(x => x.FechaUtc).HasColumnType("datetime2(7)");
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("CK_PersonaPatentes_Efecto", "[Efecto] IN (1, 2)");
                    t.HasCheckConstraint("CK_PersonaPatentes_Motivo", "LEN(LTRIM(RTRIM([Motivo]))) >= 10");
                });
            });

            // =====================================
            // FAMILIA
            // =====================================

            modelBuilder.Entity<Familia>()
                .HasOne(f => f.FamiliaPadre)
                .WithMany(f => f.FamiliasHijas)
                .HasForeignKey(f => f.FamiliaPadreId)
                .OnDelete(DeleteBehavior.Restrict);


            // =====================================
            // FAMILIA - PATENTE
            // =====================================

            modelBuilder.Entity<FamiliaPatente>()
                .HasKey(fp =>
                    new
                    {
                        fp.FamiliaId,
                        fp.PatenteId
                    });

            modelBuilder.Entity<FamiliaPatente>()
                .HasOne(fp => fp.Familia)
                .WithMany(f => f.Patentes)
                .HasForeignKey(fp => fp.FamiliaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<FamiliaPatente>()
                .HasOne(fp => fp.Patente)
                .WithMany(p => p.Familias)
                .HasForeignKey(fp => fp.PatenteId)
                .OnDelete(DeleteBehavior.Cascade);


            // =====================================
            // ROL - FAMILIA
            // =====================================

            modelBuilder.Entity<RolFamilia>()
                .HasKey(rf =>
                    new
                    {
                        rf.RolId,
                        rf.FamiliaId
                    });

            modelBuilder.Entity<RolFamilia>()
                .HasOne(rf => rf.Rol)
                .WithMany(r => r.Familias)
                .HasForeignKey(rf => rf.RolId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RolFamilia>()
                .HasOne(rf => rf.Familia)
                .WithMany(f => f.Roles)
                .HasForeignKey(rf => rf.FamiliaId)
                .OnDelete(DeleteBehavior.Cascade);

            // =============================
            // USUARIO
            // =============================

            modelBuilder.Entity<Usuario>()
                .Property(u => u.Username)
                .UseCollation("Latin1_General_100_CI_AS");

            modelBuilder.Entity<Usuario>()
                .Property(u => u.EmailLogin)
                .UseCollation("Latin1_General_100_CI_AS");

            modelBuilder.Entity<Usuario>()
                .ToTable("Usuarios", table => table.HasCheckConstraint(
                    "CK_Usuarios_CredencialLocal",
                    "[PasswordHash] IS NULL OR LEN(LTRIM(RTRIM([PasswordHash]))) > 0"));

            modelBuilder.Entity<Usuario>()
                .HasIndex(u => u.Username)
                .IsUnique();

            modelBuilder.Entity<Usuario>()
                .HasIndex(u => u.EmailLogin)
                .IsUnique();

            modelBuilder.Entity<Usuario>()
                .HasIndex(u => u.PersonaId)
                .IsUnique();

            modelBuilder.Entity<Usuario>()
                .HasOne(u => u.Persona)
                .WithOne(p => p.Usuario)
                .HasForeignKey<Usuario>(u => u.PersonaId)
                .OnDelete(DeleteBehavior.Restrict);


            // =============================
            // INVITACIONES
            // =============================

            modelBuilder.Entity<InvitacionCliente>(entity =>
            {
                entity.Property(i => i.EmailDestino).UseCollation("Latin1_General_100_CI_AS");
                entity.Property(i => i.TokenHash).IsUnicode(false).IsFixedLength()
                    .UseCollation("Latin1_General_100_BIN2");
                entity.HasIndex(i => i.TokenHash).IsUnique();
                entity.HasIndex(i => new { i.PersonaId, i.FechaConsumida, i.FechaInvalidacion });
                entity.HasOne(i => i.Persona).WithMany()
                    .HasForeignKey(i => i.PersonaId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.EmitidaPorUsuario).WithMany()
                    .HasForeignKey(i => i.EmitidaPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
                // 48 h es el máximo de un token. Un autorregistro puede acortarlo, nunca extenderlo.
                entity.ToTable("InvitacionesCliente", table => table.HasCheckConstraint(
                    "CK_InvitacionesCliente_Vigencia",
                    "[FechaExpiracion] > [FechaCreacion] AND [FechaExpiracion] <= DATEADD(hour, 48, [FechaCreacion])"));
            });

            modelBuilder.Entity<AutorregistroCliente>(entity =>
            {
                entity.Property(a => a.EmailNormalizado).UseCollation("Latin1_General_100_CI_AS");
                entity.HasOne(a => a.Persona).WithMany()
                    .HasForeignKey(a => a.PersonaId).OnDelete(DeleteBehavior.Restrict);
                // Un único autorregistro pendiente por correo y por Persona, también ante concurrencia.
                entity.HasIndex(a => a.EmailNormalizado).IsUnique().HasFilter("[FechaCierre] IS NULL");
                entity.HasIndex(a => a.PersonaId).IsUnique().HasFilter("[FechaCierre] IS NULL");
                entity.HasIndex(a => new { a.FechaCierre, a.FechaVencimiento });
                entity.ToTable("AutorregistrosCliente", table => table.HasCheckConstraint(
                    "CK_AutorregistrosCliente_Vencimiento", "[FechaVencimiento] > [FechaSolicitud]"));
            });

            // =============================
            // VEHÍCULO
            // =============================

            modelBuilder.Entity<Vehiculo>()
                .HasIndex(v => v.Vin)
                .IsUnique();

            modelBuilder.Entity<Vehiculo>()
                .HasIndex(v => v.Patente)
                .IsUnique();

            modelBuilder.Entity<Vehiculo>()
                .Property(v => v.FechaCreacion)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<Vehiculo>()
                .HasOne(v => v.Marca)
                .WithMany()
                .HasForeignKey(v => v.MarcaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Vehiculo>()
                .HasOne(v => v.Modelo)
                .WithMany(m => m.Vehiculos)
                .HasForeignKey(v => v.ModeloId)
                .OnDelete(DeleteBehavior.Restrict);


            // =============================
            // MARCA
            // =============================

            modelBuilder.Entity<Marca>()
                .HasIndex(m => m.Nombre)
                .IsUnique();

            modelBuilder.Entity<Marca>()
                .Property(m => m.FechaCreacion)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // MODELO
            // =============================

            modelBuilder.Entity<Modelo>()
                .HasOne(m => m.Marca)
                .WithMany(m => m.Modelos)
                .HasForeignKey(m => m.MarcaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Modelo>()
                .HasIndex(m => new
                {
                    m.MarcaId,
                    m.Nombre
                })
                .IsUnique();

            modelBuilder.Entity<Modelo>()
                .Property(m => m.FechaCreacion)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // TURNO
            // =============================

            modelBuilder.Entity<ConfiguracionRecepcion>(e =>
            {
                e.ToTable("ConfiguracionRecepcion", t => {
                    t.HasCheckConstraint("CK_ConfiguracionRecepcion_Unica", "[Id] = 1");
                    t.HasCheckConstraint("CK_ConfiguracionRecepcion_Cupo", "[CupoDiario] >= 0");
                    t.HasCheckConstraint("CK_ConfiguracionRecepcion_Tolerancia", "[ToleranciaMinutos] BETWEEN 0 AND 1440");
                    t.HasCheckConstraint("CK_ConfiguracionRecepcion_DiasMaximos", "[DiasMaximosReserva] BETWEEN 1 AND 365");
                    t.HasCheckConstraint("CK_ConfiguracionRecepcion_MesesSinVolver", "[MesesSinVolver] BETWEEN 0 AND 24");
                });
                e.Property(x => x.Id).ValueGeneratedNever();
                e.Property(x => x.ZonaHoraria).HasMaxLength(100).IsRequired();
                e.HasData(new ConfiguracionRecepcion { Id = 1, CupoDiario = 24, ToleranciaMinutos = 30, DiasMaximosReserva = 30, MesesSinVolver = 6,
                    ZonaHoraria = "Argentina Standard Time" });
            });
            modelBuilder.Entity<CierreCaja>(e =>
            {
                e.ToTable("CierresCaja");
                foreach (var importe in new[] { nameof(CierreCaja.Efectivo), nameof(CierreCaja.TarjetaCredito), nameof(CierreCaja.TarjetaDebito),
                             nameof(CierreCaja.Transferencia), nameof(CierreCaja.FondoInicial), nameof(CierreCaja.EfectivoContado) })
                    e.Property<decimal>(importe).HasColumnType("decimal(18,2)");
                e.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<RecordatorioCliente>(e =>
            {
                e.ToTable("RecordatoriosCliente");
                e.HasIndex(r => new { r.Tipo, r.RecursoId, r.Referencia, r.Numero }).IsUnique();
            });
            modelBuilder.Entity<CupoRecepcionFecha>(e =>
            {
                e.ToTable("CuposRecepcionFecha", t => t.HasCheckConstraint("CK_CuposRecepcionFecha_Cupo", "[Cupo] >= 0"));
                e.HasKey(x => x.Fecha);
                e.Property(x => x.Fecha).HasColumnType("date");
            });
            modelBuilder.Entity<Turno>().HasIndex(t => new { t.FechaInicio, t.Estado });
            modelBuilder.Entity<Turno>()
                .HasOne(t => t.Vehiculo)
                .WithMany(v => v.Turnos)
                .HasForeignKey(t => t.VehiculoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Turno>()
                .HasOne(t => t.Cliente)
                .WithMany()
                .HasForeignKey(t => t.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Turno>()
                .HasOne(t => t.CreadoPorUsuario)
                .WithMany()
                .HasForeignKey(t => t.CreadoPorUsuarioId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Turno>()
                .Property(t => t.FechaCreacion)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<Turno>()
                .HasOne(t => t.Servicio)
                .WithMany()
                .HasForeignKey(t => t.ServicioId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Turno>().Property(t => t.ServicioNombre).HasMaxLength(120);
            modelBuilder.Entity<Turno>().Property(t => t.ServicioPrecio).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Servicio>(entity =>
            {
                entity.Property(s => s.Nombre).HasMaxLength(120);
                entity.Property(s => s.Descripcion).HasMaxLength(300);
                entity.Property(s => s.Precio).HasColumnType("decimal(18,2)");
                entity.HasIndex(s => s.Nombre).IsUnique();
                entity.ToTable("Servicios", t => t.HasCheckConstraint("CK_Servicios_Precio", "[Precio] > 0"));
            });


            // =============================
            // TURNO - INGRESO VEHÍCULO
            // 1 : 1
            // =============================

            modelBuilder.Entity<Turno>()
                .HasOne(t => t.IngresoVehiculo)
                .WithOne(i => i.Turno)
                .HasForeignKey<IngresoVehiculo>(i => i.TurnoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IngresoVehiculo>()
                .HasIndex(i => i.TurnoId)
                .IsUnique();

            modelBuilder.Entity<IngresoVehiculo>()
                .Property(i => i.FechaIngreso)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<IngresoVehiculo>()
                .HasOne(i => i.Vehiculo)
                .WithMany(v => v.IngresosVehiculo)
                .HasForeignKey(i => i.VehiculoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IngresoVehiculo>()
                .HasOne(i => i.RegistradoPorUsuario)
                .WithMany()
                .HasForeignKey(i => i.RegistradoPorUsuarioId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IngresoVehiculo>()
                .HasOne(i => i.GarantiaAplicada)
                .WithMany()
                .HasForeignKey(i => i.GarantiaAplicadaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IngresoVehiculo>()
                .HasIndex(i => i.VehiculoId)
                .IsUnique()
                .HasFilter("[FechaEgreso] IS NULL");

            modelBuilder.Entity<IngresoVehiculo>()
                .ToTable("IngresosVehiculo", table =>
                {
                    table.HasCheckConstraint("CK_IngresosVehiculo_Accesorios", "[Accesorios] >= 0 AND [Accesorios] <= 63");
                    table.HasCheckConstraint("CK_IngresosVehiculo_Combustible", "[NivelCombustible] IN (0, 1, 2, 3, 4)");
                    table.HasCheckConstraint("CK_IngresosVehiculo_EstadoExterior", "([EstadoExterior] = 0 AND [ObservacionesEstadoExterior] IS NULL) OR ([EstadoExterior] = 1 AND [ObservacionesEstadoExterior] IS NOT NULL AND LEN(LTRIM(RTRIM([ObservacionesEstadoExterior]))) > 0)");
                    table.HasCheckConstraint("CK_IngresosVehiculo_Fechas", "[FechaEgreso] IS NULL OR [FechaEgreso] >= [FechaIngreso]");
                    table.HasCheckConstraint("CK_IngresosVehiculo_Kilometraje", "[Kilometraje] >= 0");
                    table.HasCheckConstraint("CK_IngresosVehiculo_OtrosAccesorios", "(([Accesorios] & 32) = 0 AND [OtrosAccesorios] IS NULL) OR (([Accesorios] & 32) = 32 AND [OtrosAccesorios] IS NOT NULL AND LEN(LTRIM(RTRIM([OtrosAccesorios]))) > 0)");
                    table.HasCheckConstraint("CK_IngresosVehiculo_Snapshot", "LEN(LTRIM(RTRIM([ClienteNombreSnapshot]))) > 0 AND LEN(LTRIM(RTRIM([ClienteDniSnapshot]))) > 0 AND LEN(LTRIM(RTRIM([VehiculoPatenteSnapshot]))) > 0 AND LEN(LTRIM(RTRIM([VehiculoDescripcionSnapshot]))) > 0");
                    table.HasCheckConstraint("CK_IngresosVehiculo_Verificacion", "[DatosVerificadosConCliente] = 1");
                });


            // =============================
            // INGRESO VEHICULO - ORDEN DE TRABAJO
            // 1 : 0..1
            // =============================

            modelBuilder.Entity<IngresoVehiculo>()
                .HasOne(i => i.OrdenTrabajo)
                .WithOne(o => o.IngresoVehiculo)
                .HasForeignKey<OrdenTrabajo>(o => o.IngresoVehiculoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OrdenTrabajo>()
                .HasIndex(o => o.IngresoVehiculoId)
                .IsUnique();


            // =============================
            // ORDEN DE TRABAJO - MECÁNICO
            // =============================

            modelBuilder.Entity<OrdenTrabajo>()
                .HasOne(o => o.Mecanico)
                .WithMany()
                .HasForeignKey(o => o.MecanicoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OrdenTrabajo>()
                .HasOne(o => o.CreadaPorUsuario)
                .WithMany()
                .HasForeignKey(o => o.CreadaPorUsuarioId)
                .OnDelete(DeleteBehavior.Restrict);


            // =============================
            // ORDEN DE TRABAJO - ESTADOS
            // =============================

            modelBuilder.Entity<OrdenTrabajoEstadoHistorial>()
                .HasOne(h => h.OrdenTrabajo)
                .WithMany(o => o.HistorialEstados)
                .HasForeignKey(h => h.OrdenTrabajoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<OrdenTrabajoEstadoHistorial>()
                .HasOne(h => h.Mecanico)
                .WithMany()
                .HasForeignKey(h => h.MecanicoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<OrdenTrabajoEstadoHistorial>()
                .Property(h => h.Fecha)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // DIAGNÓSTICO
            // =============================

            modelBuilder.Entity<Diagnostico>()
                .HasOne(d => d.OrdenTrabajo)
                .WithOne(o => o.Diagnostico)
                .HasForeignKey<Diagnostico>(d => d.OrdenTrabajoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Diagnostico>()
                .HasIndex(d => d.OrdenTrabajoId)
                .IsUnique();

            modelBuilder.Entity<Diagnostico>()
                .Property(d => d.FechaUltimaModificacion)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<DiagnosticoHistorial>()
                .HasOne(h => h.Diagnostico)
                .WithMany(d => d.Historial)
                .HasForeignKey(h => h.DiagnosticoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<DiagnosticoHistorial>()
                .HasOne(h => h.Mecanico)
                .WithMany()
                .HasForeignKey(h => h.MecanicoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<DiagnosticoHistorial>()
                .Property(h => h.Fecha)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // PRESUPUESTO
            // =============================

            modelBuilder.Entity<Presupuesto>()
                .HasOne(p => p.OrdenTrabajo)
                .WithOne(o => o.Presupuesto)
                .HasForeignKey<Presupuesto>(p => p.OrdenTrabajoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Presupuesto>()
                .HasOne(p => p.Mecanico)
                .WithMany()
                .HasForeignKey(p => p.MecanicoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Presupuesto>()
                .Property(p => p.FechaUltimaModificacion)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<PresupuestoHistorial>()
                .Property(p => p.Fecha)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<PresupuestoItem>()
                .HasOne(i => i.Presupuesto)
                .WithMany(p => p.Items)
                .HasForeignKey(i => i.PresupuestoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PresupuestoHistorial>()
                .HasOne(h => h.Presupuesto)
                .WithMany(p => p.Historial)
                .HasForeignKey(h => h.PresupuestoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PresupuestoHistorial>()
                .HasOne(h => h.Mecanico)
                .WithMany()
                .HasForeignKey(h => h.MecanicoId)
                .OnDelete(DeleteBehavior.Restrict);


            // =============================
            // CALIFICACIÓN
            // =============================

            modelBuilder.Entity<CalificacionTrabajo>()
                .HasOne(c => c.OrdenTrabajo)
                .WithOne(o => o.Calificacion)
                .HasForeignKey<CalificacionTrabajo>(c => c.OrdenTrabajoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CalificacionTrabajo>()
                .HasIndex(c => c.OrdenTrabajoId)
                .IsUnique();

            modelBuilder.Entity<CalificacionTrabajo>()
                .HasOne(c => c.Cliente)
                .WithMany()
                .HasForeignKey(c => c.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CalificacionTrabajo>()
                .ToTable("Calificaciones", table => table.HasCheckConstraint(
                    "CK_Calificaciones_Puntuacion", "[Puntuacion] >= 1 AND [Puntuacion] <= 5"));

            modelBuilder.Entity<CalificacionTrabajo>()
                .Property(c => c.Fecha)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // FACTURA
            // =============================

            modelBuilder.Entity<Factura>()
                .HasOne(f => f.OrdenTrabajo)
                .WithOne(o => o.Factura)
                .HasForeignKey<Factura>(f => f.OrdenTrabajoId)
                .OnDelete(DeleteBehavior.Restrict);

            // Una sola factura vigente por orden: la anulada se conserva y libera el lugar.
            // El filtro la oculta de toda consulta que no la pida expresamente (IgnoreQueryFilters).
            modelBuilder.Entity<Factura>()
                .HasIndex(f => f.OrdenTrabajoId)
                .IsUnique()
                .HasFilter("[Estado] <> 2");
            modelBuilder.Entity<Factura>().HasQueryFilter(f => f.Estado != Models.Enums.EstadoFactura.Anulada);

            modelBuilder.Entity<AnulacionCobro>(e =>
            {
                e.ToTable("AnulacionesCobro");
                e.Property(a => a.Motivo).HasMaxLength(500).IsRequired();
                e.HasOne(a => a.Factura).WithMany(f => f.Anulaciones).HasForeignKey(a => a.FacturaId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(a => a.Pago).WithMany().HasForeignKey(a => a.PagoId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(a => a.Usuario).WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Factura>()
                .HasIndex(f => f.NumeroFactura)
                .IsUnique();

            modelBuilder.Entity<Factura>()
                .HasOne(f => f.PresupuestoVersionOrigen).WithMany()
                .HasForeignKey(f => f.PresupuestoVersionOrigenId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Factura>()
                .Property(f => f.FechaEmision)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // PAGO
            // =============================

            modelBuilder.Entity<Pago>()
                .Property(p => p.FechaPago)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // STOCK
            // =============================

            modelBuilder.Entity<MovimientoStock>()
                .Property(m => m.Fecha)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<Repuesto>()
                .Property(r => r.FechaCreacion)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<Repuesto>()
                .HasIndex(r => r.SKU)
                .IsUnique();

            modelBuilder.Entity<Vehiculo>().ToTable("Vehiculos", t => t.HasCheckConstraint("CK_Vehiculos_ReferenciaCatalogoManual",
                "([MarcaId] IS NOT NULL AND [MarcaManual] IS NULL AND (([ModeloId] IS NOT NULL AND [ModeloManual] IS NULL) OR ([ModeloId] IS NULL AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0))) OR " +
                "([MarcaId] IS NULL AND [ModeloId] IS NULL AND [MarcaManual] IS NOT NULL AND LEN(LTRIM(RTRIM([MarcaManual]))) > 0 AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0)"));
            modelBuilder.Entity<RepuestoModeloCompatible>(e =>
            {
                e.ToTable("RepuestoModeloCompatible");
                e.HasKey(x => new { x.RepuestoId, x.ModeloId });
                e.HasOne(x => x.Repuesto).WithMany().HasForeignKey(x => x.RepuestoId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Modelo).WithMany().HasForeignKey(x => x.ModeloId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Proveedor>().Property(p => p.Apellido).IsRequired();
            modelBuilder.Entity<Proveedor>().Property(p => p.Telefono).IsRequired();
            modelBuilder.Entity<Proveedor>().Property(p => p.Email).IsRequired();

            modelBuilder.Entity<Proveedor>()
                .Property(p => p.FechaCreacion)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<MovimientoStock>()
                .HasOne(m => m.Repuesto)
                .WithMany(r => r.Movimientos)
                .HasForeignKey(m => m.RepuestoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ProveedorRepuesto>()
                .HasOne(pr => pr.Proveedor)
                .WithMany(p => p.Repuestos)
                .HasForeignKey(pr => pr.ProveedorId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ProveedorRepuesto>()
                .HasOne(pr => pr.Repuesto)
                .WithMany(r => r.Proveedores)
                .HasForeignKey(pr => pr.RepuestoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoStock>()
                .HasOne(m => m.ProveedorRepuesto)
                .WithMany()
                .HasForeignKey(m => m.ProveedorRepuestoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ProveedorRepuesto>()
                .HasIndex(pr => new
                {
                    pr.ProveedorId,
                    pr.RepuestoId
                })
                .IsUnique();

            modelBuilder.Entity<PresupuestoItem>()
                .HasOne(i => i.Repuesto)
                .WithMany(r => r.PresupuestoItems)
                .HasForeignKey(i => i.RepuestoId)
                .OnDelete(DeleteBehavior.Restrict);


            // =============================
            // DOMINIO VEHICULAR
            // =============================

            modelBuilder.Entity<DominioVehicular>()
                .HasIndex(d => d.VehiculoId)
                .IsUnique()
                .HasFilter("[FechaHasta] IS NULL");

            modelBuilder.Entity<DominioVehicular>()
                .Property(d => d.FechaDesde)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // EVIDENCIAS
            // =============================

            modelBuilder.Entity<EvidenciaTrabajo>()
                .Property(e => e.Fecha)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<EvidenciaTrabajo>()
                .HasOne(e => e.OrdenTrabajo).WithMany(o => o.Evidencias)
                .HasForeignKey(e => e.OrdenTrabajoId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<EvidenciaTrabajo>()
                .HasOne(e => e.SubidaPorUsuario).WithMany()
                .HasForeignKey(e => e.SubidaPorUsuarioId).OnDelete(DeleteBehavior.Restrict);

            // Snapshots de envíos y asociaciones de evidencia histórica.
            modelBuilder.Entity<PresupuestoVersion>(entity =>
            {
                entity.HasOne(v => v.Presupuesto).WithMany(p => p.Versiones)
                    .HasForeignKey(v => v.PresupuestoId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(v => v.EnviadaPorUsuario).WithMany()
                    .HasForeignKey(v => v.EnviadaPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(v => v.DecididaPorUsuario).WithMany()
                    .HasForeignKey(v => v.DecididaPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(v => new { v.PresupuestoId, v.NumeroVersion }).IsUnique();
                entity.Property(v => v.Total).HasPrecision(18, 2);
                entity.Property(v => v.MotivoRechazo).HasMaxLength(1000);
                entity.ToTable(t =>
                {
                    t.HasCheckConstraint("CK_PresupuestoVersiones_NumeroVersion", "[NumeroVersion] > 0");
                    t.HasCheckConstraint("CK_PresupuestoVersiones_Total", "[Total] >= 0");
                });
            });
            modelBuilder.Entity<PresupuestoVersionItem>(entity =>
            {
                entity.HasOne(i => i.PresupuestoVersion).WithMany(v => v.Items)
                    .HasForeignKey(i => i.PresupuestoVersionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.Repuesto).WithMany()
                    .HasForeignKey(i => i.RepuestoId).OnDelete(DeleteBehavior.Restrict);
                entity.Property(i => i.Descripcion).IsRequired();
                entity.Property(i => i.PrecioUnitario).HasPrecision(18, 2);
                entity.Ignore(i => i.Subtotal);
                entity.ToTable(t =>
                {
                    t.HasCheckConstraint("CK_PresupuestoVersionItems_Cantidad", "[Cantidad] > 0");
                    t.HasCheckConstraint("CK_PresupuestoVersionItems_PrecioUnitario", "[PrecioUnitario] >= 0");
                });
            });
            modelBuilder.Entity<CierreOrden>(entity =>
            {
                entity.HasOne(c => c.OrdenTrabajo).WithOne(o => o.Cierre)
                    .HasForeignKey<CierreOrden>(c => c.OrdenTrabajoId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(c => c.Usuario).WithMany()
                    .HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(c => c.OrdenTrabajoId).IsUnique();
                entity.Property(c => c.Detalle).IsRequired().HasMaxLength(1000);
            });
            modelBuilder.Entity<CierreOrdenItem>(entity =>
            {
                entity.HasOne(i => i.CierreOrden).WithMany(c => c.Items)
                    .HasForeignKey(i => i.CierreOrdenId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.PresupuestoVersionItem).WithMany()
                    .HasForeignKey(i => i.PresupuestoVersionItemId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(i => new { i.CierreOrdenId, i.PresupuestoVersionItemId }).IsUnique();
                entity.ToTable(t => t.HasCheckConstraint("CK_CierreOrdenItems_Cantidad", "[CantidadRealizada] >= 0"));
            });
            modelBuilder.Entity<CierreOrdenMaterial>(entity =>
            {
                entity.HasOne(m => m.CierreOrden).WithMany(c => c.Materiales)
                    .HasForeignKey(m => m.CierreOrdenId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(m => m.Repuesto).WithMany()
                    .HasForeignKey(m => m.RepuestoId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(m => new { m.CierreOrdenId, m.RepuestoId }).IsUnique();
                entity.ToTable(t => t.HasCheckConstraint("CK_CierreOrdenMateriales_Cantidades",
                    "[CantidadComprometida] >= 0 AND [CantidadUtilizada] >= 0 AND [CantidadReintegrada] >= 0 AND [CantidadUtilizada] + [CantidadReintegrada] <= [CantidadComprometida]"));
            });
            modelBuilder.Entity<PresupuestoVersionEvidencia>(entity =>
            {
                entity.HasKey(e => new { e.PresupuestoVersionId, e.EvidenciaTrabajoId });
                entity.HasOne(e => e.PresupuestoVersion).WithMany(v => v.Evidencias)
                    .HasForeignKey(e => e.PresupuestoVersionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.EvidenciaTrabajo).WithMany(e => e.PresupuestoVersiones)
                    .HasForeignKey(e => e.EvidenciaTrabajoId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<DiagnosticoHistorialEvidencia>(entity =>
            {
                entity.HasKey(e => new { e.DiagnosticoHistorialId, e.EvidenciaTrabajoId });
                entity.HasOne(e => e.DiagnosticoHistorial).WithMany(h => h.Evidencias)
                    .HasForeignKey(e => e.DiagnosticoHistorialId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.EvidenciaTrabajo).WithMany(e => e.DiagnosticoHistoriales)
                    .HasForeignKey(e => e.EvidenciaTrabajoId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<DiagnosticoHistorial>()
                .HasOne(h => h.RegistradoPorUsuario).WithMany()
                .HasForeignKey(h => h.RegistradoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);


            // =============================
            // AUDITORÍA
            // =============================

            modelBuilder.Entity<Auditoria>()
                .Property(a => a.Fecha)
                .HasDefaultValueSql("GETDATE()");

            modelBuilder.Entity<Auditoria>()
                .HasOne(a => a.Usuario).WithMany()
                .HasForeignKey(a => a.UsuarioId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Repuesto>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_Repuestos_StockActual", "[StockActual] >= 0");
                t.HasCheckConstraint("CK_Repuestos_StockMinimo", "[StockMinimo] >= 0");
            });

            modelBuilder.Entity<ProveedorRepuesto>()
                .HasAlternateKey(pr => new { pr.Id, pr.RepuestoId });
            modelBuilder.Entity<ProveedorRepuesto>()
                .HasIndex(pr => pr.RepuestoId)
                .IsUnique().HasFilter("[Principal] = 1 AND [Activo] = 1");
            modelBuilder.Entity<ProveedorRepuesto>().Property(pr => pr.Activo).HasDefaultValue(true);

            modelBuilder.Entity<MovimientoStock>()
                .HasOne(m => m.RealizadoPorUsuario).WithMany()
                .HasForeignKey(m => m.RealizadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<MovimientoStock>().ToTable(t =>
            {
                t.HasCheckConstraint("CK_MovimientosStock_Cantidad", "[Cantidad] <> 0");
                // Valores actuales del enum: IngresoCompra=0, EgresoOrdenTrabajo=1, Ajuste=2, ReintegroOrdenTrabajo=3.
                t.HasCheckConstraint("CK_MovimientosStock_TipoDatos",
                    "([Tipo] = 0 AND [Cantidad] > 0 AND [ProveedorRepuestoId] IS NOT NULL) OR " +
                    "([Tipo] = 1 AND [Cantidad] < 0 AND [OrdenTrabajoId] IS NOT NULL) OR " +
                    "([Tipo] = 2 AND [Cantidad] <> 0) OR " +
                    "([Tipo] = 3 AND [Cantidad] > 0 AND [OrdenTrabajoId] IS NOT NULL)");
            });

            modelBuilder.Entity<LoteRepuesto>(entity =>
            {
                entity.HasKey(l => l.Id);
                entity.Property(l => l.CodigoLote).IsRequired().HasMaxLength(50);
                entity.Property(l => l.PrecioCompra).HasPrecision(18, 2);
                entity.HasIndex(l => l.CodigoLote).IsUnique();
                entity.HasIndex(l => new { l.RepuestoId, l.FechaIngreso, l.Id });
                entity.HasOne(l => l.Repuesto).WithMany(r => r.Lotes)
                    .HasForeignKey(l => l.RepuestoId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.ProveedorRepuesto).WithMany(pr => pr.Lotes)
                    .HasForeignKey(l => new { l.ProveedorRepuestoId, l.RepuestoId })
                    .HasPrincipalKey(pr => new { pr.Id, pr.RepuestoId })
                    .OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(t =>
                {
                    t.HasCheckConstraint("CK_LotesRepuesto_CantidadIngresada", "[CantidadIngresada] > 0");
                    t.HasCheckConstraint("CK_LotesRepuesto_CantidadDisponible",
                        "[CantidadDisponible] >= 0 AND [CantidadDisponible] <= [CantidadIngresada]");
                    t.HasCheckConstraint("CK_LotesRepuesto_PrecioCompra", "[PrecioCompra] > 0");
                    t.HasCheckConstraint("CK_LotesRepuesto_CodigoLote", "LEN(LTRIM(RTRIM([CodigoLote]))) > 0");
                });
            });

            // Compras: ninguna baja de proveedor, usuario o repuesto puede arrastrarse las
            // ordenes. Son entidades protegidas por DVH/DVV: un borrado en cascada se llevaria
            // filas sin actualizar el verificador vertical y dejaria la base comprometida.
            // Mismo criterio que MovimientoStockLote, y la aplicacion da de baja en logico.
            modelBuilder.Entity<OrdenCompra>(entity =>
            {
                entity.HasOne(o => o.Proveedor).WithMany()
                    .HasForeignKey(o => o.ProveedorId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(o => o.RegistradaPorUsuario).WithMany()
                    .HasForeignKey(o => o.RegistradaPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<OrdenCompraItem>(entity =>
            {
                entity.HasOne(i => i.OrdenCompra).WithMany(o => o.Items)
                    .HasForeignKey(i => i.OrdenCompraId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.Repuesto).WithMany()
                    .HasForeignKey(i => i.RepuestoId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<MovimientoStockLote>(entity =>
            {
                entity.HasKey(d => new { d.MovimientoStockId, d.LoteRepuestoId });
                entity.HasIndex(d => d.LoteRepuestoId);
                entity.HasOne(d => d.MovimientoStock).WithMany(m => m.Lotes)
                    .HasForeignKey(d => d.MovimientoStockId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(d => d.LoteRepuesto).WithMany(l => l.Movimientos)
                    .HasForeignKey(d => d.LoteRepuestoId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(t => t.HasCheckConstraint("CK_MovimientosStockLote_Cantidad", "[Cantidad] > 0"));
            });

            modelBuilder.Entity<Auditoria>().HasIndex(a => a.Fecha);
            modelBuilder.Entity<CambioEmailCliente>(e =>
            {
                e.HasKey(c => c.UsuarioId);
                e.Property(c => c.UsuarioId).ValueGeneratedNever();
                e.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(c => c.TokenHash).IsUnique();
                e.ToTable("CambiosEmailCliente", t => t.HasCheckConstraint("CK_CambiosEmailCliente_Vigencia", "[FechaExpiracion] > [FechaCreacion]"));
            });
            modelBuilder.Entity<IntentoAcceso>(e =>
            {
                e.HasKey(i => i.UsuarioId);
                e.Property(i => i.UsuarioId).ValueGeneratedNever();
                e.HasOne(i => i.Usuario).WithMany().HasForeignKey(i => i.UsuarioId).OnDelete(DeleteBehavior.Cascade);
                e.ToTable("IntentosAcceso", t => t.HasCheckConstraint("CK_IntentosAcceso_Fallidos", "[Fallidos] >= 0"));
            });
            modelBuilder.Entity<SesionAuditoria>(e =>
            {
                e.HasKey(s => s.Id);
                e.Property(s => s.Id).ValueGeneratedNever();
                e.HasAlternateKey(s => new { s.Id, s.UsuarioId });
                e.HasOne(s => s.Usuario).WithMany().HasForeignKey(s => s.UsuarioId).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(s => new { s.UsuarioId, s.InicioUtc });
                e.ToTable("SesionesAuditoria", t => t.HasCheckConstraint("CK_SesionesAuditoria_Cierre",
                    "([CierreUtc] IS NULL AND [MotivoCierre] IS NULL) OR ([CierreUtc] IS NOT NULL AND [CierreUtc] >= [InicioUtc] AND [MotivoCierre] IS NOT NULL)"));
            });
            modelBuilder.Entity<Auditoria>(e =>
            {
                e.HasOne(a => a.SesionAuditoria).WithMany(s => s.Eventos)
                    .HasForeignKey(a => new { a.SesionAuditoriaId, a.UsuarioId })
                    .HasPrincipalKey(s => new { s.Id, s.UsuarioId }).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(a => new { a.SesionAuditoriaId, a.FechaUtc, a.Id });
                e.HasIndex(a => new { a.Accion, a.FechaUtc, a.Id });
                e.ToTable("Auditorias", t =>
                {
                    t.HasCheckConstraint("CK_Auditorias_Sesion", "[SesionAuditoriaId] IS NULL OR ([UsuarioId] IS NOT NULL AND [FechaUtc] IS NOT NULL)");
                    t.HasCheckConstraint("CK_Auditorias_Resultado", "[Resultado] IS NULL OR [Resultado] IN ('Exito','Rechazado','Fallo')");
                });
            });


            // =============================
            // NOTIFICACIONES
            // =============================

            modelBuilder.Entity<Notificacion>()
                .Property(n => n.Fecha)
                .HasDefaultValueSql("GETDATE()");


            // =============================
            // GARANTÍA
            // =============================

            modelBuilder.Entity<Garantia>()
                .HasOne(g => g.OrdenTrabajo)
                .WithOne(o => o.Garantia)
                .HasForeignKey<Garantia>(g => g.OrdenTrabajoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Garantia>()
                .HasIndex(g => g.OrdenTrabajoId)
                .IsUnique();

            modelBuilder.Entity<GarantiaItem>()
                .HasOne(gi => gi.Garantia)
                .WithMany(g => g.Items)
                .HasForeignKey(gi => gi.GarantiaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<GarantiaItem>()
                .HasOne(gi => gi.FacturaItem)
                .WithMany()
                .HasForeignKey(gi => gi.FacturaItemId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Garantia>()
                .HasOne(g => g.CreadaPorUsuario)
                .WithMany()
                .HasForeignKey(g => g.CreadaPorUsuarioId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
