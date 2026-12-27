using BCrypt.Net;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace MecaniCar360.Data
{
    public static class InicializadorBD
    {
        public static void Inicializar(
            MecaniCarContext context, IConfiguration configuration)
        {
            // Rechaza, antes de cualquier escritura, una base con historial de migraciones anterior o desconocido.
            ControlHistorialMigraciones.ExigirCompatible(context);

            // Exists/HasTables sólo inspeccionan la base: no crean esquema ni datos.
            var databaseCreator = context.GetService<IRelationalDatabaseCreator>();
            var tieneTablas = databaseCreator.Exists() && databaseCreator.HasTables();
            var bootstrapEmail = tieneTablas
                ? ValidarBootstrap(context, configuration)
                : ActivacionAdminInicial.EmailConfigurado(configuration);

            // Sólo migrar después de validar la instalación y el destinatario explícito.
            context.Database.Migrate();

            InicializarSeguridad(context);

            // =====================================
            // ADMINISTRADOR
            // =====================================

            if (bootstrapEmail != null)
                CrearAdministrador(context, bootstrapEmail);

            CrearCatalogoVehicular(context);

            context.SaveChanges();
        }


        // La presencia de roles/familias identifica una instalación ya configurada.
        // No inferir instalación nueva por asociaciones vacías: pueden haberse quitado legítimamente.
        public static void InicializarSeguridad(MecaniCarContext context)
        {
            using var transaction = context.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
            var inicial = !context.Roles.Any() && !context.Familias.Any();
            var agregarAltaVehiculoPropio = !context.Patentes.Any(p => p.Nombre == "CLIENTE_VEHICULO_CREAR");
            var agregarCierreOrden = !context.Patentes.Any(p => p.Nombre == "ORDEN_CERRAR");
            // Bases anteriores a categorías/compras/negocio: sus familias y asociaciones nunca se crearon (el seed sólo las sembraba en
            // instalaciones nuevas). Alta única POR FAMILIA, disparada por la ausencia de esa familia: una familia existente conserva
            // exactamente sus asociaciones (una revocación posterior es legítima y no se restaura).
            var familiasExistentes = !inicial
                ? context.Familias.Where(f => f.Nombre == "CATEGORIAS" || f.Nombre == "COMPRAS" || f.Nombre == "NEGOCIO").Select(f => f.Nombre).ToList()
                : new List<string>();
            bool FaltaFamilia(string n) => !inicial && !familiasExistentes.Contains(n);
            var crearCategorias = FaltaFamilia("CATEGORIAS"); var crearCompras = FaltaFamilia("COMPRAS"); var crearNegocio = FaltaFamilia("NEGOCIO");
            // División de patentes en bases ya sembradas: antes de CrearPatentes (que sólo crea las nuevas
            // sin asociarlas) y antes de retirar nada. Cada división verifica que ningún rol cambie de alcance.
            if (!inicial)
            {
                var dividirProveedor = !context.Patentes.Any(p => p.Nombre == "STOCK_PROVEEDOR_MODIFICAR");
                DivisionPatentes.Dividir(context, "STOCK_MOVIMIENTO",
                    new[] { "STOCK_MOVIMIENTO_VER", "STOCK_INGRESO_REGISTRAR", "STOCK_SALIDA_REGISTRAR", "STOCK_AJUSTE_REGISTRAR" },
                    conservarVieja: false);
                if (dividirProveedor)
                    DivisionPatentes.Dividir(context, "STOCK_MODIFICAR", new[] { "STOCK_PROVEEDOR_MODIFICAR" }, conservarVieja: true);
            }
            CrearRoles(context);
            CrearPatentes(context);
            CrearPatente(context, "SEGURIDAD_ADMINISTRAR");
            CrearPatente(context, "USUARIO_PERMISOS_ADMINISTRAR");
            CrearPatente(context, "CLIENTE_VEHICULO_CREAR");
            CrearPatente(context, "ORDEN_CERRAR");
            context.SaveChanges();
            if (inicial)
            {
                CrearFamilias(context);
                AsociarPatentesAFamilias(context);
                AsociarFamiliasARoles(context);
            }
            if (crearCategorias)
            {
                CrearFamilia(context, "CATEGORIAS", "STOCK");
                foreach (var p in new[] { "CATEGORIA_VER", "CATEGORIA_CREAR", "CATEGORIA_MODIFICAR", "CATEGORIA_DESACTIVAR" }) AsociarPatente(context, "CATEGORIAS", p);
            }
            if (crearCompras)
            {
                CrearFamilia(context, "COMPRAS", "STOCK");
                foreach (var p in new[] { "COMPRA_VER", "COMPRA_CREAR", "COMPRA_CONFIRMAR", "COMPRA_ANULAR" }) AsociarPatente(context, "COMPRAS", p);
            }
            if (crearNegocio)
            {
                CrearFamilia(context, "NEGOCIO", "ADMINISTRACION");
                AsociarPatente(context, "NEGOCIO", "NEGOCIO_CONFIGURAR");
            }
            // Alta única de la capacidad nueva; no restaurar asociaciones revocadas posteriormente.
            if (agregarAltaVehiculoPropio)
                AsociarPatente(context, "MIS_VEHICULOS", "CLIENTE_VEHICULO_CREAR");
            // Cierre sin reparación / cancelación: CAJA por su familia; ADMIN las posee todas. Alta única (no restaura revocaciones).
            if (agregarCierreOrden)
                AsociarPatente(context, "ORDENES_CAJA", "ORDEN_CERRAR");
            // Retirada TURNO_CONFIRMAR (los turnos nacen Confirmado; la operación no existe),
            // también en bases ya sembradas. El catálogo (Patente/FamiliaPatente) no integra DVH/DVV; sí las excepciones individuales (PersonaPatente).
            EliminarExcepcionesDePatentes(context, new[] { "TURNO_CONFIRMAR" });
            context.FamiliaPatentes.RemoveRange(context.FamiliaPatentes
                .Where(fp => fp.Patente.Nombre == "TURNO_CONFIRMAR").ToList());
            context.Patentes.RemoveRange(context.Patentes
                .Where(pt => pt.Nombre == "TURNO_CONFIRMAR").ToList());
            context.SaveChanges();
            RetirarCatalogoObsoleto(context);
            transaction.Commit();
        }

        // Patentes sin ningún punto de verificación en el código (las decisiones de presupuesto del
        // cliente usan CLIENTE_PRESUPUESTO_APROBAR/RECHAZAR) y las familias que quedan vacías sin ellas.
        // Idempotente y sin efecto en una instalación nueva. No toca otras asociaciones.
        public static readonly string[] PatentesRetiradas =
        {
            "DIAGNOSTICO_FINALIZAR", "ENTREGA_REGISTRAR", "PRESUPUESTO_APROBAR",
            "PRESUPUESTO_RECHAZAR", "STOCK_ALERTAS"
        };

        public static readonly string[] FamiliasRetiradas = { "ALERTAS", "ENTREGA" };

        // Patentes que introdujeron pasos únicos del seed: si faltan, la base no recibió la actualización del catálogo.
        public static readonly string[] PatentesObligatorias =
            { "SEGURIDAD_ADMINISTRAR", "CLIENTE_VEHICULO_CREAR", "ORDEN_CERRAR",
              "STOCK_MOVIMIENTO_VER", "STOCK_INGRESO_REGISTRAR", "STOCK_SALIDA_REGISTRAR", "STOCK_AJUSTE_REGISTRAR",
              "STOCK_PROVEEDOR_MODIFICAR", "USUARIO_PERMISOS_ADMINISTRAR" };

        /// <summary>
        /// Diagnóstico de SOLO LECTURA del catálogo persistido (no escribe, no migra, no siembra). Sirve también en
        /// modo aceptación, donde el seed se omite deliberadamente. Devuelve mensajes; vacío = consistente.
        /// </summary>
        public static IReadOnlyList<string> DiagnosticarCatalogo(MecaniCarContext context)
        {
            var nombres = context.Patentes.AsNoTracking().Select(p => p.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var mensajes = new List<string>();
            foreach (var faltante in PatentesObligatorias.Where(n => !nombres.Contains(n)))
                mensajes.Add($"Patente obligatoria ausente: {faltante}. Inicie la aplicación sin Arranque:ModoAceptacion para aplicar la actualización del catálogo.");
            foreach (var obsoleta in PatentesRetiradas.Append("TURNO_CONFIRMAR").Where(nombres.Contains))
                mensajes.Add($"Patente obsoleta presente: {obsoleta}. Se retira al iniciar sin Arranque:ModoAceptacion.");
            var familias = context.Familias.AsNoTracking().Select(f => f.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var obsoleta in FamiliasRetiradas.Where(familias.Contains))
                mensajes.Add($"Familia obsoleta presente: {obsoleta}.");
            return mensajes;
        }

        // Una patente retirada no puede dejar excepciones individuales huérfanas (FK) ni resolverse como permiso.
        private static void EliminarExcepcionesDePatentes(MecaniCarContext context, IReadOnlyCollection<string> nombres)
        {
            var huerfanas = context.PersonaPatentes.Include(x => x.Patente)
                .Where(x => nombres.Contains(x.Patente.Nombre)).ToList();
            foreach (var x in huerfanas)
                context.Auditorias.Add(new Auditoria
                {
                    Accion = "PERMISO_INDIVIDUAL_ELIMINADO", Entidad = "Persona", EntidadId = x.PersonaId,
                    Descripcion = $"Patente {x.Patente.Nombre}; {x.Efecto}; patente retirada del catálogo.",
                    Fecha = DateTime.Now, FechaUtc = DateTime.UtcNow, Resultado = "Exito"
                });
            context.PersonaPatentes.RemoveRange(huerfanas);
            context.SaveChanges();
        }

        private static void RetirarCatalogoObsoleto(MecaniCarContext context)
        {
            EliminarExcepcionesDePatentes(context, PatentesRetiradas);
            context.FamiliaPatentes.RemoveRange(context.FamiliaPatentes
                .Where(fp => PatentesRetiradas.Contains(fp.Patente.Nombre)).ToList());
            context.Patentes.RemoveRange(context.Patentes
                .Where(pt => PatentesRetiradas.Contains(pt.Nombre)).ToList());
            context.SaveChanges();

            // Sólo se retira una familia obsoleta si quedó sin patentes ni hijas.
            var vacias = context.Familias
                .Where(f => FamiliasRetiradas.Contains(f.Nombre)
                    && !f.Patentes.Any() && !f.FamiliasHijas.Any())
                .ToList();
            if (vacias.Count == 0) return;
            var ids = vacias.Select(f => f.Id).ToList();
            context.RolFamilias.RemoveRange(context.RolFamilias.Where(rf => ids.Contains(rf.FamiliaId)).ToList());
            context.Familias.RemoveRange(vacias);
            context.SaveChanges();
        }

        // =====================================================
        // CATÁLOGO VEHICULAR
        // =====================================================

        private static void CrearCatalogoVehicular(MecaniCarContext context)
        {
            var catalogo = new (string Marca, string[] Modelos)[]
            {
                ("VOLKSWAGEN", new[] { "Gol", "Gol Trend", "Polo", "Virtus", "Voyage", "Fox", "Suran", "Saveiro", "Amarok", "T-Cross", "Nivus", "Taos" }),
                ("CHEVROLET", new[] { "Corsa", "Classic", "Agile", "Onix", "Prisma", "Cruze", "Tracker", "Spin", "S10", "Montana" }),
                ("FORD", new[] { "Ka", "Fiesta", "Focus", "EcoSport", "Territory", "Ranger", "Maverick" }),
                ("FIAT", new[] { "Uno", "Palio", "Siena", "Strada", "Toro", "Cronos", "Argo", "Mobi" }),
                ("RENAULT", new[] { "Clio", "Sandero", "Logan", "Duster", "Kangoo", "Fluence", "Captur", "Oroch" }),
                ("TOYOTA", new[] { "Etios", "Yaris", "Corolla", "Corolla Cross", "Hilux", "SW4" }),
                ("PEUGEOT", new[] { "206", "207", "208", "307", "308", "408", "Partner", "2008" }),
                ("CITROËN", new[] { "C3", "C4", "C4 Cactus", "Berlingo" }),
                ("HONDA", new[] { "Fit", "City", "Civic", "HR-V", "CR-V" }),
                ("NISSAN", new[] { "March", "Versa", "Sentra", "Kicks", "Frontier" }),
                ("JEEP", new[] { "Renegade", "Compass", "Commander" }),
                ("RAM", new[] { "Rampage", "1500" }),
                ("MERCEDES-BENZ", new[] { "Clase A", "Clase C", "Sprinter" }),
                ("AUDI", new[] { "A3", "A4", "Q3", "Q5" }),
                ("BMW", new[] { "Serie 1", "Serie 3", "X1", "X3" }),
            };

            foreach (var entrada in catalogo)
            {
                // Misma comparación por nombre que los services, ejecutada con la collation SQL.
                var nombreMarca = entrada.Marca.Trim();
                var claveMarca = nombreMarca.ToUpper();
                var marca = context.Marcas.FirstOrDefault(m => m.Nombre.ToUpper() == claveMarca);
                if (marca == null)
                {
                    marca = new Marca { Nombre = nombreMarca, Activo = true, FechaCreacion = DateTime.UtcNow };
                    context.Marcas.Add(marca);
                    context.SaveChanges();
                }

                // Sólo completar faltantes: no cambiar nombres, fechas ni estados existentes.
                foreach (var nombre in entrada.Modelos)
                {
                    var nombreModelo = nombre.Trim();
                    var claveModelo = nombreModelo.ToUpper();
                    if (!context.Modelos.Any(m => m.MarcaId == marca.Id && m.Nombre.ToUpper() == claveModelo))
                        context.Modelos.Add(new Modelo
                        {
                            Nombre = nombreModelo, MarcaId = marca.Id,
                            Activo = true, FechaCreacion = DateTime.UtcNow
                        });
                }
                context.SaveChanges();
            }
        }

        // =====================================================
        // ROLES
        // =====================================================

        private static void CrearRoles(
            MecaniCarContext context)
        {
            CrearRol(
                context,
                RolesSistema.ADMIN);

            CrearRol(
                context,
                RolesSistema.MECANICO);

            CrearRol(
                context,
                RolesSistema.STOCK);

            CrearRol(
                context,
                RolesSistema.CAJA);

            CrearRol(
                context,
                RolesSistema.CLIENTE,
                true);

            context.SaveChanges();
        }


        private static void CrearRol(
            MecaniCarContext context,
            string nombre,
            bool esRolCliente = false)
        {
            var rol =
                context.Roles
                    .FirstOrDefault(
                        r => r.Nombre == nombre);

            if (rol == null)
            {
                context.Roles.Add(
                    new Rol
                    {
                        Nombre = nombre,
                        EsRolCliente =
                            esRolCliente,
                        Activo = true,
                        FechaCreacion =
                            DateTime.Now
                    });
            }
            else
            {
                rol.EsRolCliente =
                    esRolCliente;
            }
        }


        // =====================================================
        // FAMILIAS
        // =====================================================

        private static void CrearFamilias(
            MecaniCarContext context)
        {
            // -------------------------------------
            // ADMINISTRACION
            // -------------------------------------

            CrearFamilia(
                context,
                "ADMINISTRACION");

            CrearFamilia(context, "AUDITORIA", "ADMINISTRACION");
            CrearFamilia(context, "DASHBOARD", "ADMINISTRACION");
            CrearFamilia(context, "REPORTES", "ADMINISTRACION");

            CrearFamilia(
                context,
                "USUARIOS",
                "ADMINISTRACION");

            CrearFamilia(
                context,
                "PERSONAS",
                "ADMINISTRACION");

            CrearFamilia(
                context,
                "ROLES_Y_PERMISOS",
                "ADMINISTRACION");


            // -------------------------------------
            // OPERACIONES
            // -------------------------------------

            CrearFamilia(
                context,
                "OPERACIONES");

            CrearFamilia(
                context,
                "TURNOS",
                "OPERACIONES");

            CrearFamilia(
                context,
                "INGRESOS",
                "OPERACIONES");

            CrearFamilia(
                context,
                "ORDENES",
                "OPERACIONES");

            CrearFamilia(
                context,
                "ORDENES_CONSULTA",
                "ORDENES");

            CrearFamilia(
                context,
                "ORDENES_MECANICO",
                "ORDENES");

            CrearFamilia(
                context,
                "ORDENES_CAJA",
                "ORDENES");

            CrearFamilia(
                context,
                "DIAGNOSTICOS",
                "OPERACIONES");

            CrearFamilia(
                context,
                "PRESUPUESTOS",
                "OPERACIONES");

            CrearFamilia(
                context,
                "GARANTIAS",
                "OPERACIONES");


            // -------------------------------------
            // STOCK
            // -------------------------------------

            CrearFamilia(
                context,
                "STOCK");

            CrearFamilia(
                context,
                "REPUESTOS",
                "STOCK");

            CrearFamilia(
                context,
                "REPUESTOS_CONSULTA",
                "REPUESTOS");

            CrearFamilia(
                context,
                "REPUESTOS_GESTION",
                "REPUESTOS");

            CrearFamilia(
                context,
                "MOVIMIENTOS",
                "STOCK");


            CrearFamilia(
                context,
                "PROVEEDORES",
                "STOCK");

            CrearFamilia(
                context,
                "CATEGORIAS",
                "STOCK");

            CrearFamilia(
                context,
                "COMPRAS",
                "STOCK");

            CrearFamilia(
                context,
                "NEGOCIO",
                "ADMINISTRACION");


            // -------------------------------------
            // FACTURACION
            // -------------------------------------

            CrearFamilia(
                context,
                "FACTURACION");

            CrearFamilia(
                context,
                "FACTURAS",
                "FACTURACION");

            CrearFamilia(
                context,
                "PAGOS",
                "FACTURACION");



            // -------------------------------------
            // VEHICULOS
            // -------------------------------------

            CrearFamilia(
                context,
                "VEHICULOS");


            // -------------------------------------
            // CLIENTE
            // -------------------------------------

            CrearFamilia(
                context,
                "CLIENTE");

            CrearFamilia(
                context,
                "MIS_TURNOS",
                "CLIENTE");

            CrearFamilia(
                context,
                "MIS_VEHICULOS",
                "CLIENTE");

            CrearFamilia(
                context,
                "MIS_ORDENES",
                "CLIENTE");

            CrearFamilia(
                context,
                "MIS_PRESUPUESTOS",
                "CLIENTE");

            CrearFamilia(
                context,
                "MIS_FACTURAS",
                "CLIENTE");

            context.SaveChanges();
        }


        private static void CrearFamilia(
            MecaniCarContext context,
            string nombre,
            string? familiaPadre = null)
        {
            var familia =
                context.Familias
                    .FirstOrDefault(
                        f => f.Nombre == nombre);

            if (familia == null)
            {
                familia = new Familia
                {
                    Nombre = nombre,
                    Activo = true
                };

                context.Familias.Add(familia);

                context.SaveChanges();
            }

            if (familiaPadre != null)
            {
                var padre =
                    context.Familias
                        .FirstOrDefault(
                            f => f.Nombre ==
                                 familiaPadre);

                if (padre != null)
                {
                    familia.FamiliaPadreId =
                        padre.Id;
                }
            }
        }


        // =====================================================
        // PATENTES
        // =====================================================

        private static void CrearPatentes(
            MecaniCarContext context)
        {
            CrearPatente(context, "AUDITORIA_VER");
            CrearPatente(context, "DASHBOARD_VER");
            CrearPatente(context, "REPORTES_VER");
            CrearPatente(context, "NOTIFICACION_VER");
            CrearPatente(context, "EVIDENCIA_VER");
            CrearPatente(context, "EVIDENCIA_CREAR");
            CrearPatente(context, "CLIENTE_CALIFICACION_CREAR");
            // -------------------------------------
            // USUARIOS
            // -------------------------------------

            CrearPatente(
                context,
                "USUARIO_VER");

            CrearPatente(
                context,
                "USUARIO_CREAR");

            CrearPatente(
                context,
                "USUARIO_MODIFICAR");

            CrearPatente(
                context,
                "USUARIO_DESACTIVAR");


            // -------------------------------------
            // PERSONAS
            // -------------------------------------

            CrearPatente(
                context,
                "PERSONA_VER");

            CrearPatente(
                context,
                "PERSONA_CREAR");

            CrearPatente(
                context,
                "PERSONA_MODIFICAR");

            CrearPatente(
                context,
                "PERSONA_DESACTIVAR");


            // -------------------------------------
            // ROLES
            // -------------------------------------

            CrearPatente(
                context,
                "ROL_VER");

            CrearPatente(
                context,
                "ROL_CREAR");

            CrearPatente(
                context,
                "ROL_MODIFICAR");

            CrearPatente(
                context,
                "ROL_DESACTIVAR");


            // -------------------------------------
            // TURNOS
            // -------------------------------------

            CrearPatente(
                context,
                "TURNO_VER");

            CrearPatente(
                context,
                "TURNO_CREAR");

            CrearPatente(
                context,
                "TURNO_MODIFICAR");

            CrearPatente(
                context,
                "TURNO_CANCELAR");


            // -------------------------------------
            // INGRESOS
            // -------------------------------------

            CrearPatente(
                context,
                "INGRESO_VER");

            CrearPatente(
                context,
                "INGRESO_REGISTRAR");


            // -------------------------------------
            // ORDENES - CONSULTA
            // -------------------------------------

            CrearPatente(
                context,
                "ORDEN_VER");

            CrearPatente(
                context,
                "ORDEN_VER_DETALLE");


            // -------------------------------------
            // ORDENES - MECANICO
            // -------------------------------------

            CrearPatente(
                context,
                "ORDEN_CAMBIAR_ESTADO");

            CrearPatente(
                context,
                "ORDEN_FINALIZAR");

            CrearPatente(
                context,
                "ORDEN_MODIFICAR");


            // -------------------------------------
            // ORDENES - CAJA
            // -------------------------------------

            CrearPatente(
                context,
                "ORDEN_ASIGNAR_MECANICO");

            CrearPatente(
                context,
                "ORDEN_ENTREGAR");


            // -------------------------------------
            // DIAGNOSTICOS
            // -------------------------------------

            CrearPatente(
                context,
                "DIAGNOSTICO_VER");

            CrearPatente(
                context,
                "DIAGNOSTICO_CREAR");

            CrearPatente(
                context,
                "DIAGNOSTICO_MODIFICAR");


            CrearPatente(
                context,
                "DIAGNOSTICO_HISTORIAL");


            // -------------------------------------
            // PRESUPUESTOS
            // -------------------------------------

            CrearPatente(
                context,
                "PRESUPUESTO_VER");

            CrearPatente(
                context,
                "PRESUPUESTO_CREAR");

            CrearPatente(
                context,
                "PRESUPUESTO_MODIFICAR");

            CrearPatente(
                context,
                "PRESUPUESTO_ENVIAR");



            // -------------------------------------
            // GARANTIAS
            // -------------------------------------

            CrearPatente(
                context,
                "GARANTIA_VER");

            CrearPatente(
                context,
                "GARANTIA_VER_PROPIA");

            CrearPatente(
                context,
                "GARANTIA_CREAR");

            CrearPatente(
                context,
                "GARANTIA_ANULAR");

            // -------------------------------------
            // STOCK
            // -------------------------------------

            CrearPatente(
                context,
                "STOCK_VER");

            CrearPatente(
                context,
                "STOCK_CREAR");

            CrearPatente(
                context,
                "STOCK_MODIFICAR");

            CrearPatente(context, "STOCK_MOVIMIENTO_VER");
            CrearPatente(context, "STOCK_INGRESO_REGISTRAR");
            CrearPatente(context, "STOCK_SALIDA_REGISTRAR");
            CrearPatente(context, "STOCK_AJUSTE_REGISTRAR");
            CrearPatente(context, "STOCK_PROVEEDOR_MODIFICAR");

            // R06 - categorías de repuestos
            CrearPatente(context, "CATEGORIA_VER");
            CrearPatente(context, "CATEGORIA_CREAR");
            CrearPatente(context, "CATEGORIA_MODIFICAR");
            CrearPatente(context, "CATEGORIA_DESACTIVAR");

            // R07 - órdenes de compra a proveedor
            CrearPatente(context, "COMPRA_VER");
            CrearPatente(context, "COMPRA_CREAR");
            CrearPatente(context, "COMPRA_CONFIRMAR");
            CrearPatente(context, "COMPRA_ANULAR");

            // Datos del negocio en los comprobantes
            CrearPatente(context, "NEGOCIO_CONFIGURAR");



            // -------------------------------------
            // PROVEEDORES
            // -------------------------------------

            CrearPatente(
                context,
                "PROVEEDOR_VER");

            CrearPatente(
                context,
                "PROVEEDOR_CREAR");

            CrearPatente(
                context,
                "PROVEEDOR_MODIFICAR");

            CrearPatente(
                context,
                "PROVEEDOR_DESACTIVAR");


            // -------------------------------------
            // VEHICULOS
            // -------------------------------------

            CrearPatente(
                context,
                "VEHICULO_VER");

            CrearPatente(
                context,
                "VEHICULO_CREAR");

            CrearPatente(
                context,
                "VEHICULO_MODIFICAR");


            // -------------------------------------
            // FACTURAS
            // -------------------------------------

            CrearPatente(
                context,
                "FACTURA_VER");

            CrearPatente(
                context,
                "FACTURA_CREAR");

            // Sin familia: sólo ADMIN anula facturas y pagos.
            CrearPatente(
                context,
                "FACTURA_ANULAR");


            // -------------------------------------
            // PAGOS
            // -------------------------------------

            CrearPatente(
                context,
                "PAGO_VER");

            CrearPatente(
                context,
                "PAGO_REGISTRAR");


            // -------------------------------------
            // ENTREGA
            // -------------------------------------



            // -------------------------------------
            // CLIENTE
            // -------------------------------------

            CrearPatente(
                context,
                "CLIENTE_TURNO_VER");

            CrearPatente(
                context,
                "CLIENTE_TURNO_CREAR");

            CrearPatente(
                context,
                "CLIENTE_TURNO_CANCELAR");

            CrearPatente(
                context,
                "CLIENTE_VEHICULO_VER");

            CrearPatente(
                context,
                "CLIENTE_ORDEN_VER");

            CrearPatente(
                context,
                "CLIENTE_PRESUPUESTO_VER");

            CrearPatente(
                context,
                "CLIENTE_PRESUPUESTO_APROBAR");

            CrearPatente(
                context,
                "CLIENTE_PRESUPUESTO_RECHAZAR");

            CrearPatente(
                context,
                "CLIENTE_FACTURA_VER");


            context.SaveChanges();
        }


        private static void CrearPatente(
            MecaniCarContext context,
            string nombre)
        {
            var patente =
                context.Patentes
                    .FirstOrDefault(
                        p => p.Nombre == nombre);

            if (patente == null)
            {
                context.Patentes.Add(
                    new Patente
                    {
                        Nombre = nombre,
                        Activo = true
                    });
            }
        }


        // =====================================================
        // FAMILIA - PATENTE
        // =====================================================

        private static void AsociarPatentesAFamilias(
            MecaniCarContext context)
        {
            AsociarPatente(context, "AUDITORIA", "AUDITORIA_VER");
            AsociarPatente(context, "DASHBOARD", "DASHBOARD_VER");
            AsociarPatente(context, "REPORTES", "REPORTES_VER");
            AsociarPatente(context, "ORDENES_MECANICO", "EVIDENCIA_VER");
            AsociarPatente(context, "ORDENES_MECANICO", "EVIDENCIA_CREAR");
            AsociarPatente(context, "MIS_ORDENES", "EVIDENCIA_VER");
            foreach (var familia in new[] { "CLIENTE", "ORDENES_MECANICO", "ORDENES_CAJA", "STOCK" })
                AsociarPatente(context, familia, "NOTIFICACION_VER");
            // Calificar no es una consulta de orden: requiere una patente de escritura propia.
            AsociarPatente(context, "MIS_ORDENES", "CLIENTE_CALIFICACION_CREAR");
            AsociarPatente(context, "MIS_ORDENES", "GARANTIA_VER_PROPIA");

            // -------------------------------------
            // USUARIOS
            // -------------------------------------

            AsociarPatente(
                context,
                "USUARIOS",
                "USUARIO_VER");

            AsociarPatente(
                context,
                "USUARIOS",
                "USUARIO_CREAR");

            AsociarPatente(
                context,
                "USUARIOS",
                "USUARIO_MODIFICAR");

            AsociarPatente(
                context,
                "USUARIOS",
                "USUARIO_DESACTIVAR");


            // -------------------------------------
            // PERSONAS
            // -------------------------------------

            AsociarPatente(
                context,
                "PERSONAS",
                "PERSONA_VER");

            AsociarPatente(
                context,
                "PERSONAS",
                "PERSONA_CREAR");

            AsociarPatente(
                context,
                "PERSONAS",
                "PERSONA_MODIFICAR");

            AsociarPatente(
                context,
                "PERSONAS",
                "PERSONA_DESACTIVAR");


            // -------------------------------------
            // ROLES
            // -------------------------------------

            AsociarPatente(
                context,
                "ROLES_Y_PERMISOS",
                "ROL_VER");

            AsociarPatente(
                context,
                "ROLES_Y_PERMISOS",
                "ROL_CREAR");

            AsociarPatente(
                context,
                "ROLES_Y_PERMISOS",
                "ROL_MODIFICAR");

            AsociarPatente(
                context,
                "ROLES_Y_PERMISOS",
                "ROL_DESACTIVAR");


            // -------------------------------------
            // TURNOS
            // -------------------------------------

            AsociarPatente(
                context,
                "TURNOS",
                "TURNO_VER");

            AsociarPatente(
                context,
                "TURNOS",
                "TURNO_CREAR");

            AsociarPatente(
                context,
                "TURNOS",
                "TURNO_MODIFICAR");

            AsociarPatente(
                context,
                "TURNOS",
                "TURNO_CANCELAR");


            // -------------------------------------
            // INGRESOS
            // -------------------------------------

            AsociarPatente(
                context,
                "INGRESOS",
                "INGRESO_VER");

            AsociarPatente(
                context,
                "INGRESOS",
                "INGRESO_REGISTRAR");


            // -------------------------------------
            // ORDENES - CONSULTA
            // -------------------------------------

            AsociarPatente(
                context,
                "ORDENES_CONSULTA",
                "ORDEN_VER");

            AsociarPatente(
                context,
                "ORDENES_CONSULTA",
                "ORDEN_VER_DETALLE");


            // -------------------------------------
            // ORDENES - MECANICO
            // -------------------------------------

            AsociarPatente(
                context,
                "ORDENES_MECANICO",
                "ORDEN_CAMBIAR_ESTADO");

            AsociarPatente(
                context,
                "ORDENES_MECANICO",
                "ORDEN_FINALIZAR");

            AsociarPatente(
                context,
                "ORDENES_MECANICO",
                "ORDEN_MODIFICAR");


            // -------------------------------------
            // ORDENES - CAJA
            // -------------------------------------

            AsociarPatente(
                context,
                "ORDENES_CAJA",
                "ORDEN_ENTREGAR");


            // -------------------------------------
            // DIAGNOSTICOS
            // -------------------------------------

            AsociarPatente(
                context,
                "DIAGNOSTICOS",
                "DIAGNOSTICO_VER");

            AsociarPatente(
                context,
                "DIAGNOSTICOS",
                "DIAGNOSTICO_CREAR");

            AsociarPatente(
                context,
                "DIAGNOSTICOS",
                "DIAGNOSTICO_MODIFICAR");


            AsociarPatente(
                context,
                "DIAGNOSTICOS",
                "DIAGNOSTICO_HISTORIAL");


            // -------------------------------------
            // PRESUPUESTOS
            // -------------------------------------

            AsociarPatente(
                context,
                "PRESUPUESTOS",
                "PRESUPUESTO_VER");

            AsociarPatente(
                context,
                "PRESUPUESTOS",
                "PRESUPUESTO_CREAR");

            AsociarPatente(
                context,
                "PRESUPUESTOS",
                "PRESUPUESTO_MODIFICAR");

            AsociarPatente(
                context,
                "PRESUPUESTOS",
                "PRESUPUESTO_ENVIAR");



            // -------------------------------------
            // GARANTIAS
            // -------------------------------------

            AsociarPatente(
                context,
                "GARANTIAS",
                "GARANTIA_VER");

            AsociarPatente(
                context,
                "GARANTIAS",
                "GARANTIA_CREAR");

            // Retirar únicamente anulación de GARANTIAS, también en bases ya sembradas.
            // Conservar las asociaciones de consulta propia; ADMIN mantiene el bypass.
            var asociacionesGarantiaRetiradas = context.FamiliaPatentes
                .Where(fp => fp.Familia.Nombre == "GARANTIAS" &&
                    fp.Patente.Nombre == "GARANTIA_ANULAR")
                .ToList();
            context.FamiliaPatentes.RemoveRange(asociacionesGarantiaRetiradas);

            // -------------------------------------
            // REPUESTOS - CONSULTA
            // -------------------------------------

            AsociarPatente(
                context,
                "REPUESTOS_CONSULTA",
                "STOCK_VER");


            // -------------------------------------
            // REPUESTOS - GESTION
            // -------------------------------------

            AsociarPatente(
                context,
                "REPUESTOS_GESTION",
                "STOCK_VER");

            AsociarPatente(
                context,
                "REPUESTOS_GESTION",
                "STOCK_CREAR");

            AsociarPatente(
                context,
                "REPUESTOS_GESTION",
                "STOCK_MODIFICAR");

            AsociarPatente(context, "REPUESTOS_GESTION", "STOCK_PROVEEDOR_MODIFICAR");


            // -------------------------------------
            // MOVIMIENTOS
            // -------------------------------------

            AsociarPatente(context, "MOVIMIENTOS", "STOCK_MOVIMIENTO_VER");
            AsociarPatente(context, "MOVIMIENTOS", "STOCK_INGRESO_REGISTRAR");
            AsociarPatente(context, "MOVIMIENTOS", "STOCK_SALIDA_REGISTRAR");
            AsociarPatente(context, "MOVIMIENTOS", "STOCK_AJUSTE_REGISTRAR");


            // -------------------------------------
            // ALERTAS
            // -------------------------------------



            // -------------------------------------
            // PROVEEDORES
            // -------------------------------------

            AsociarPatente(
                context,
                "PROVEEDORES",
                "PROVEEDOR_VER");

            AsociarPatente(
                context,
                "PROVEEDORES",
                "PROVEEDOR_CREAR");

            AsociarPatente(
                context,
                "PROVEEDORES",
                "PROVEEDOR_MODIFICAR");

            AsociarPatente(
                context,
                "PROVEEDORES",
                "PROVEEDOR_DESACTIVAR");

            AsociarPatente(context, "CATEGORIAS", "CATEGORIA_VER");
            AsociarPatente(context, "CATEGORIAS", "CATEGORIA_CREAR");
            AsociarPatente(context, "CATEGORIAS", "CATEGORIA_MODIFICAR");
            AsociarPatente(context, "CATEGORIAS", "CATEGORIA_DESACTIVAR");

            AsociarPatente(context, "COMPRAS", "COMPRA_VER");
            AsociarPatente(context, "COMPRAS", "COMPRA_CREAR");
            AsociarPatente(context, "COMPRAS", "COMPRA_CONFIRMAR");
            AsociarPatente(context, "COMPRAS", "COMPRA_ANULAR");

            AsociarPatente(context, "NEGOCIO", "NEGOCIO_CONFIGURAR");


            // -------------------------------------
            // VEHICULOS
            // -------------------------------------

            AsociarPatente(
                context,
                "VEHICULOS",
                "VEHICULO_VER");

            AsociarPatente(
                context,
                "VEHICULOS",
                "VEHICULO_CREAR");

            AsociarPatente(
                context,
                "VEHICULOS",
                "VEHICULO_MODIFICAR");


            // -------------------------------------
            // FACTURAS
            // -------------------------------------

            AsociarPatente(
                context,
                "FACTURAS",
                "FACTURA_VER");

            AsociarPatente(
                context,
                "FACTURAS",
                "FACTURA_CREAR");


            // -------------------------------------
            // PAGOS
            // -------------------------------------

            AsociarPatente(
                context,
                "PAGOS",
                "PAGO_VER");

            AsociarPatente(
                context,
                "PAGOS",
                "PAGO_REGISTRAR");


            // -------------------------------------
            // ENTREGA
            // -------------------------------------



            // -------------------------------------
            // CLIENTE - TURNOS
            // -------------------------------------

            AsociarPatente(
                context,
                "MIS_TURNOS",
                "CLIENTE_TURNO_VER");

            AsociarPatente(
                context,
                "MIS_TURNOS",
                "CLIENTE_TURNO_CREAR");

            AsociarPatente(
                context,
                "MIS_TURNOS",
                "CLIENTE_TURNO_CANCELAR");


            // -------------------------------------
            // CLIENTE - VEHICULOS
            // -------------------------------------

            AsociarPatente(
                context,
                "MIS_VEHICULOS",
                "CLIENTE_VEHICULO_VER");


            // -------------------------------------
            // CLIENTE - ORDENES
            // -------------------------------------

            AsociarPatente(
                context,
                "MIS_ORDENES",
                "CLIENTE_ORDEN_VER");


            // -------------------------------------
            // CLIENTE - PRESUPUESTOS
            // -------------------------------------

            AsociarPatente(
                context,
                "MIS_PRESUPUESTOS",
                "CLIENTE_PRESUPUESTO_VER");

            AsociarPatente(
                context,
                "MIS_PRESUPUESTOS",
                "CLIENTE_PRESUPUESTO_APROBAR");

            AsociarPatente(
                context,
                "MIS_PRESUPUESTOS",
                "CLIENTE_PRESUPUESTO_RECHAZAR");


            // -------------------------------------
            // CLIENTE - FACTURAS
            // -------------------------------------

            AsociarPatente(
                context,
                "MIS_FACTURAS",
                "CLIENTE_FACTURA_VER");


            context.SaveChanges();
        }


        private static void AsociarPatente(
            MecaniCarContext context,
            string familiaNombre,
            string patenteNombre)
        {
            var familia =
                context.Familias
                    .FirstOrDefault(
                        f => f.Nombre ==
                             familiaNombre);

            var patente =
                context.Patentes
                    .FirstOrDefault(
                        p => p.Nombre ==
                             patenteNombre);

            if (familia == null ||
                patente == null)
            {
                return;
            }

            var existe =
                context.FamiliaPatentes.Any(
                    fp =>
                        fp.FamiliaId ==
                        familia.Id &&
                        fp.PatenteId ==
                        patente.Id);

            if (!existe)
            {
                context.FamiliaPatentes.Add(
                    new FamiliaPatente
                    {
                        FamiliaId =
                            familia.Id,

                        PatenteId =
                            patente.Id
                    });
            }
        }


        // =====================================================
        // ROL - FAMILIA
        // =====================================================

        private static void AsociarFamiliasARoles(
            MecaniCarContext context)
        {
            // -------------------------------------
            // ADMIN
            // -------------------------------------

            var familiasAdmin = new[]
            {
                "ADMINISTRACION",
                "OPERACIONES",
                "STOCK",
                "FACTURACION",
                "VEHICULOS",
                "CLIENTE"
            };

            foreach (var familia
                in familiasAdmin)
            {
                AsociarFamilia(
                    context,
                    RolesSistema.ADMIN,
                    familia);
            }


            // -------------------------------------
            // MECANICO
            // -------------------------------------

            AsociarFamilia(
                context,
                RolesSistema.MECANICO,
                "ORDENES_CONSULTA");

            AsociarFamilia(
                context,
                RolesSistema.MECANICO,
                "ORDENES_MECANICO");

            AsociarFamilia(
                context,
                RolesSistema.MECANICO,
                "DIAGNOSTICOS");

            AsociarFamilia(
                context,
                RolesSistema.MECANICO,
                "PRESUPUESTOS");

            // Solo consulta stock.
            AsociarFamilia(
                context,
                RolesSistema.MECANICO,
                "REPUESTOS_CONSULTA");


            // -------------------------------------
            // STOCK
            // -------------------------------------

            AsociarFamilia(
                context,
                RolesSistema.STOCK,
                "STOCK");


            // -------------------------------------
            // CAJA
            // -------------------------------------

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "USUARIOS");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "PERSONAS");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "VEHICULOS");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "TURNOS");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "INGRESOS");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "ORDENES_CONSULTA");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "ORDENES_CAJA");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "FACTURACION");

            AsociarFamilia(
                context,
                RolesSistema.CAJA,
                "GARANTIAS");


            // -------------------------------------
            // CLIENTE
            // -------------------------------------

            AsociarFamilia(
                context,
                RolesSistema.CLIENTE,
                "CLIENTE");


            context.SaveChanges();
        }


        private static void AsociarFamilia(
            MecaniCarContext context,
            string rolNombre,
            string familiaNombre)
        {
            var rol =
                context.Roles
                    .FirstOrDefault(
                        r => r.Nombre ==
                             rolNombre);

            var familia =
                context.Familias
                    .FirstOrDefault(
                        f => f.Nombre ==
                             familiaNombre);

            if (rol == null ||
                familia == null)
            {
                return;
            }

            var existe =
                context.RolFamilias.Any(
                    rf =>
                        rf.RolId == rol.Id &&
                        rf.FamiliaId ==
                        familia.Id);

            if (!existe)
            {
                context.RolFamilias.Add(
                    new RolFamilia
                    {
                        RolId =
                            rol.Id,

                        FamiliaId =
                            familia.Id
                    });
            }
        }


        // =====================================================
        // ADMINISTRADOR
        // =====================================================

        private static string? ValidarBootstrap(MecaniCarContext context, IConfiguration configuration)
        {
            // Una cuenta ADMIN identificable sigue siendo existente aunque esté suspendida.
            // No habilitarla ni crear un reemplazo por cambios de username/estado.
            var administradorExistente = context.Usuarios.Any(u =>
                u.Persona.Roles.Any(pr => pr.FechaBaja == null && pr.Rol.Activo &&
                    pr.Rol.Nombre == RolesSistema.ADMIN));
            if (administradorExistente) return null;

            if (context.Usuarios.Any() || context.Personas.Any() || context.PersonaRoles.Any())
                throw new InvalidOperationException(
                    "Bootstrap ADMIN: la instalación contiene cuentas o personas sin un administrador identificable. Se requiere revisión explícita; no se crearon cuentas.");

            return ActivacionAdminInicial.EmailConfigurado(configuration);
        }

        private static void CrearAdministrador(MecaniCarContext context, string bootstrapEmail)
        {
            using var tx = context.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
            // Revalidar tras el bloqueo global: otro inicializador no puede duplicar el bootstrap.
            if (context.Usuarios.Any() || context.Personas.Any() || context.PersonaRoles.Any())
                throw new InvalidOperationException("Bootstrap ADMIN: instalación no vacía; no se creó una cuenta.");
            var rolAdmin =
                context.Roles
                    .First(
                        r =>
                            r.Nombre ==
                            RolesSistema.ADMIN);

            var persona =
                new Persona
                {
                    Nombre =
                        "Administrador",

                    Apellido =
                        "Principal",

                    Dni =
                        "00000000",

                    Telefono =
                        "1111111111",

                    Email =
                        bootstrapEmail,

                    Activo =
                        true
                };


            persona.Roles.Add(
                new PersonaRol
                {
                    Rol =
                        rolAdmin,

                    FechaAlta =
                        DateTime.Now
                });


            var usuario =
                new Usuario
                {
                    Username =
                        "admin",

                    EmailLogin =
                        bootstrapEmail,

                    PasswordHash =
                        null,

                    PrimerLogin =
                        true,

                    Activo =
                        false,

                    Persona =
                        persona,

                    FechaCreacion =
                        DateTime.Now
                };


            context.Usuarios.Add(
                usuario);

            context.SaveChanges();
            context.EnlacesPasswordCliente.Add(ActivacionAdminInicial.CrearMarca(usuario, DateTime.UtcNow));
            Services.AuditoriaService.RegistrarBootstrapAdmin(context, "ADMIN_ACTIVACION_PENDIENTE", usuario.Id);
            context.SaveChanges();
            tx.Commit();
        }
    }
}
