# Seguridad de Controllers y Services — MecaniCar360

## Política vigente: configuración técnica fuera de la interfaz operativa

Actualización: también se deniegan las consultas HTTP de `RolController.Index/Detalle` y `SeguridadController.Index/Familia/Patentes/Rol`, incluso para ADMIN, mediante `PermiteConsultarPantallasTecnicas`. Se retiraron el enlace Roles del menú y el acceso secundario a composición. Los servicios de consulta internos se conservan: no constituyen pantallas públicas. `Persona/AdministrarRoles` obtiene sus opciones con `PersonaService.ObtenerAdministracionRolesAsync` y `ObtenerRolesDisponiblesAsync`, sin depender de los controladores técnicos. La prueba de rutas operativas es estática; los rechazos se ejecutan mediante invocación directa de acciones para los cinco perfiles simulados. La aceptación HTTP con sesiones reales sigue pendiente.

La aplicación operativa no permite modificar el catálogo de roles, familias ni sus asociaciones con patentes, incluso a ADMIN. `PoliticaSeguridadEstructural` es una restricción fija, independiente del bypass de patentes y sin configuración o desbloqueo web. `RolController` bloquea Crear/Editar (GET y POST) y CambiarEstado; `SeguridadController` bloquea Editar (GET y POST), Patente, Hija y FamiliaRol. Los métodos mutantes de `RolService` y la entrada común `SeguridadService.EscribirAsync` rechazan antes de consultar dependencias, abrir transacciones o escribir.

Las consultas internas conservan sus controles anteriores, pero no se exponen mediante las pantallas técnicas bloqueadas. El menú no ofrece configuración estructural y las vistas no renderizan sus controles mutantes. Se conservan los métodos y vistas anteriores, sin nuevas cuentas, roles, migraciones ni modificación de catálogos.

La administración de empleados y `PersonaService.AsignarRolAsync/QuitarRolAsync` quedan fuera de este bloqueo: asignar roles existentes no redefine esos roles. Se mantienen las restricciones de último ADMIN, autoquita, cuenta interna activa y separación CLIENTE. Las referencias históricas de este documento a edición estructural están subordinadas a esta política.

Regresión no SQL: `SeguridadEstructuralTests` invoca todas las acciones estructurales con identidades simuladas de los cinco perfiles y los servicios sin dependencias de persistencia, comprobando rechazo y conservación de las entradas. Esto acredita rechazo previo al acceso a dependencias; no sustituye pruebas HTTP con sesiones reales ni pruebas de persistencia SQL. La aceptación de alta/baja de empleados, asignación de roles y consultas con cuentas reales continúa pendiente.

Revisión de código y pruebas en memoria. Las familias actuales de CAJA se conservaron por confirmación del usuario. No se ejecutó el seed ni se modificó la base de la aplicación. No se agregaron migraciones en esta tarea.

## Matriz de acciones

`OR` dentro de un atributo permite alternativas; atributos separados exigen todas las patentes. `conv.` indica selección convencional sin restricción HTTP explícita. Las denegaciones de ownership se devuelven como recurso no encontrado o error controlado, sin revelar datos ajenos.

| Controller | Acción | Patente | Ownership | Estado |
|---|---|---|---|---|
| AccountController | CambiarContraseña (conv.) | Excepción: cuenta propia | Cuenta autenticada; identidad por NameIdentifier | Excepción documentada |
| AccountController | CambiarContraseña (POST) | Excepción: cuenta propia | Cuenta autenticada; identidad por NameIdentifier | Excepción documentada |
| AccountController | CompletarDatos (conv.) | Excepción: cuenta propia | Cuenta autenticada; identidad por NameIdentifier | Excepción documentada |
| AccountController | CompletarDatos (POST) | Excepción: cuenta propia | Cuenta autenticada; identidad por NameIdentifier | Excepción documentada |
| AccountController | CompletarDatosExito (conv.) | Excepción: cuenta propia | Cuenta autenticada; identidad por NameIdentifier | Excepción documentada |
| AccountController | Login (conv.) | Excepción: público / autenticación | Credenciales; anónimo | Excepción documentada |
| AccountController | Login (POST) | Excepción: público / autenticación | Credenciales; anónimo | Excepción documentada |
| AccountController | Logout (POST) | Excepción: cuenta propia | Cuenta autenticada; identidad por NameIdentifier | Excepción documentada |
| DashboardController | Index (GET) | DASHBOARD_VER | Destino administrativo; otros perfiles usan Account/Inicio y sus entradas autorizadas | Revisado estáticamente 15/10/2026 |
| DiagnosticoController | Guardar (POST) | (DIAGNOSTICO_CREAR OR DIAGNOSTICO_MODIFICAR) | Mecánico asignado o ADMIN; patente específica en service | OK (código) |
| DiagnosticoController | Historial (GET) | (DIAGNOSTICO_HISTORIAL) | Mecánico asignado o ADMIN; patente específica en service | OK (código) |
| DiagnosticoController | Iniciar (POST) | (DIAGNOSTICO_CREAR) | Mecánico asignado o ADMIN; patente específica en service | OK (código) |
| DiagnosticoController | Obtener (GET) | (DIAGNOSTICO_VER) | Mecánico asignado o ADMIN; patente específica en service | OK (código) |
| FacturaController | Anular (POST) | (FACTURA_ANULAR) | Sólo ADMIN; vehículo sin entregar | OK (código) |
| FacturaController | AnularPago (POST) | (FACTURA_ANULAR) | Sólo ADMIN; vehículo sin entregar | OK (código) |
| FacturaController | Detalle (GET) | (FACTURA_VER) | Operación administrativa por patente | OK (código) |
| FacturaController | DetallePropio (GET) | (CLIENTE_FACTURA_VER) | Cliente de la OT | OK (código) |
| FacturaController | Emitir (POST) | (FACTURA_CREAR) | Operación administrativa por patente | OK (código) |
| FacturaController | Index (GET) | (FACTURA_VER) | Operación administrativa por patente | OK (código) |
| FacturaController | MisFacturas (GET) | (CLIENTE_FACTURA_VER) | Cliente de la OT | OK (código) |
| FacturaController | Pagos (GET) | (PAGO_VER) | Operación administrativa por patente | OK (código) |
| FacturaController | PagosPropios (GET) | (CLIENTE_FACTURA_VER) | Cliente de la OT | OK (código) |
| FacturaController | PorId (GET) | (FACTURA_VER) | Operación administrativa por patente | OK (código) |
| FacturaController | RegistrarPago (GET) | (PAGO_REGISTRAR) | Operación administrativa por patente | OK (código) |
| FacturaController | RegistrarPago (POST) | (PAGO_REGISTRAR) | Operación administrativa por patente | OK (código) |
| GarantiaController | Anular (POST) | (GARANTIA_ANULAR) | Operación administrativa por patente | OK (código) |
| GarantiaController | Crear (POST) | (GARANTIA_CREAR) | Operación administrativa por patente | OK (código) |
| GarantiaController | Detalle (GET) | (GARANTIA_VER) | Operación administrativa por patente | OK (código) |
| GarantiaController | EstaVigente (GET) | (GARANTIA_VER) | Operación administrativa por patente | OK (código) |
| GarantiaController | Index (GET) | (GARANTIA_VER) | Operación administrativa por patente | OK (código) |
| GarantiaController | ItemEstaCubierto (GET) | (GARANTIA_VER) | Operación administrativa por patente | OK (código) |
| GarantiaController | MisGarantias (GET) | (GARANTIA_VER_PROPIA) | Cliente de la OT | OK (código) |
| GarantiaController | PorVehiculo (GET) | (GARANTIA_VER) | Operación administrativa por patente | OK (código) |
| GarantiaController | Propia (GET) | (GARANTIA_VER_PROPIA) | Cliente de la OT | OK (código) |
| HomeController | Error (conv.) | Excepción: público / autenticación | Sin datos funcionales; público | Excepción documentada |
| HomeController | Index (conv.) | Excepción: público / autenticación | Sin datos funcionales; público | Excepción documentada |
| IngresoVehiculoController | Detalle (GET) | (INGRESO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| IngresoVehiculoController | EnTaller (GET) | (INGRESO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| IngresoVehiculoController | PorTurno (GET) | (INGRESO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| IngresoVehiculoController | Registrar (GET) | (INGRESO_REGISTRAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| IngresoVehiculoController | Registrar (POST) | (INGRESO_REGISTRAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | CambiarEstado (POST) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | Crear (conv.) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | Crear (POST) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | Detalle (conv.) | (VEHICULO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | Editar (conv.) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | Editar (POST) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| MarcaController | Index (conv.) | (VEHICULO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | CambiarEstado (POST) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | Crear (conv.) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | Crear (POST) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | Detalle (conv.) | (VEHICULO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | Editar (conv.) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | Editar (POST) | (VEHICULO_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ModeloController | Index (conv.) | (VEHICULO_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| OrdenTrabajoController | ActualizarCostoDiagnostico (POST) | (ORDEN_MODIFICAR) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN | OK (código) |
| OrdenTrabajoController | ActualizarObservaciones (POST) | (ORDEN_MODIFICAR) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN | OK (código) |
| OrdenTrabajoController | AsignarMecanico (POST) | (ORDEN_ASIGNAR_MECANICO) | Solo ADMIN efectivo, revalidado en servicio bajo transaccion; CAJA no asigna aunque posea la patente | Implementado; prueba SQL/HTTP pendiente |
| OrdenTrabajoController | DeMecanico (conv.) | (ORDEN_VER) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN; la elegibilidad como mecánico (`Helpers/ElegibilidadTecnica`) la cumple una persona activa con rol MECANICO o ADMIN vigente y cuenta activa | OK (código) |
| OrdenTrabajoController | Detalle (conv.) | (ORDEN_VER_DETALLE) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN | OK (código) |
| OrdenTrabajoController | Entregar (POST) | (ORDEN_ENTREGAR) | Patente específica; reglas de asignación / entrega | OK (código) |
| OrdenTrabajoController | Cerrar (GET y POST) | (ORDEN_CERRAR) | Patente específica (no se reutiliza ORDEN_MODIFICAR); ADMIN por su rol y CAJA por la familia ORDENES_CAJA. El servicio revalida patente, estado (`AdmiteCierre`), ausencia de factura y de cierre previo, motivo/detalle y cantidades bajo transacción Serializable; MECANICO y CLIENTE no la poseen. El botón de la vista sólo se muestra con la patente, pero no sustituye la autorización | OK (código, pruebas estructurales y SQL en base descartable) |
| OrdenTrabajoController | Finalizar (POST) | (ORDEN_FINALIZAR) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN | OK (código) |
| OrdenTrabajoController | Index (conv.) | (ORDEN_VER) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN | OK (código) |
| OrdenTrabajoController | IniciarReparacion (POST) | (ORDEN_CAMBIAR_ESTADO) | Consulta según alcance; operación técnica exige mecánico asignado o ADMIN | OK (código) |
| OrdenTrabajoController | MecanicosDisponibles (conv.) | (ORDEN_ASIGNAR_MECANICO) | Consulta auxiliar de asignación directa por ADMIN; el listado incluye a personas activas con rol MECANICO o ADMIN (un ADMIN puede asignarse a sí mismo sin rol MECANICO); control implementado por patente | Misma salvedad de AsignarMecanico |
| OrdenTrabajoController | MisOrdenes (GET) | (CLIENTE_ORDEN_VER) | Cliente de la OT | OK (código) |
| OrdenTrabajoController | Pendientes (conv.) | (ORDEN_VER) | Reglas de toma / órdenes disponibles | OK (código) |
| OrdenTrabajoController | Propia (GET) | (CLIENTE_ORDEN_VER) | Cliente de la OT | OK (código) |
| OrdenTrabajoController | TomarOrden (POST) | (ORDEN_MODIFICAR) | MECANICO activo, o ADMIN activo sin necesidad del rol MECANICO, toma voluntariamente OT pendiente sin asignar (CAJA, STOCK y CLIENTE no); reintento del mismo mecánico es idempotente; no sobrescribe a otro | OK por inspección; no nueva prueba ejecutada |
| PersonaController | Activar (POST) | (PERSONA_DESACTIVAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | AdministrarRoles (conv.) | (PERSONA_VER) AND (ROL_VER) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | AsignarRol (POST) | (ROL_MODIFICAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Crear (conv.) | (PERSONA_CREAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Crear (POST) | (PERSONA_CREAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Desactivar (POST) | (PERSONA_DESACTIVAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Detalle (conv.) | (PERSONA_VER) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Editar (conv.) | (PERSONA_MODIFICAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Editar (POST) | (PERSONA_MODIFICAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | Index (conv.) | (PERSONA_VER) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PersonaController | QuitarRol (POST) | (ROL_MODIFICAR) | Por patente; personas ADMIN y asignación ADMIN restringidas | OK (código) |
| PresupuestoController | AgregarItem (POST) | (PRESUPUESTO_MODIFICAR) | Mecánico asignado o ADMIN | OK (código) |
| PresupuestoController | Aprobar (POST) | (CLIENTE_PRESUPUESTO_APROBAR) | Solo CLIENTE habilitado propietario, sin perfil interno activo; version vigente al decidir | Implementado; prueba SQL/HTTP pendiente |
| PresupuestoController | Crear (POST) | (PRESUPUESTO_CREAR) | Mecánico asignado o ADMIN | OK (código) |
| PresupuestoController | Detalle (GET) | (PRESUPUESTO_VER) | Mecánico asignado o ADMIN | OK (código) |
| PresupuestoController | EliminarItem (POST) | (PRESUPUESTO_MODIFICAR) | Mecánico asignado o ADMIN | OK (código) |
| PresupuestoController | EnviarAprobacion (POST) | (PRESUPUESTO_ENVIAR) | Mecánico asignado o ADMIN | OK (código) |
| PresupuestoController | Obtener (GET) | (PRESUPUESTO_VER) | Mecánico asignado o ADMIN | OK (código) |
| PresupuestoController | ObtenerPropio (GET) | (CLIENTE_PRESUPUESTO_VER) | Cliente de la OT o ADMIN; versión vigente al decidir | OK (código) |
| PresupuestoController | Propio (GET) | (CLIENTE_PRESUPUESTO_VER) | Cliente de la OT o ADMIN; versión vigente al decidir | OK (código) |
| PresupuestoController | Rechazar (POST) | (CLIENTE_PRESUPUESTO_RECHAZAR) | Solo CLIENTE habilitado propietario, sin perfil interno activo; version vigente al decidir | Implementado; prueba SQL/HTTP pendiente |
| ProveedorController | CambiarEstado (POST) | (PROVEEDOR_DESACTIVAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ProveedorController | Crear (conv.) | (PROVEEDOR_CREAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ProveedorController | Crear (POST) | (PROVEEDOR_CREAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ProveedorController | Detalle (conv.) | (PROVEEDOR_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ProveedorController | Editar (conv.) | (PROVEEDOR_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ProveedorController | Editar (POST) | (PROVEEDOR_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| ProveedorController | Index (conv.) | (PROVEEDOR_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| RolController | CambiarEstado (POST) | (ROL_DESACTIVAR) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| RolController | Crear (conv.) | (ROL_CREAR) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| RolController | Crear (POST) | (ROL_CREAR) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| RolController | Detalle (conv.) | (ROL_VER) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| RolController | Editar (conv.) | (ROL_MODIFICAR) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| RolController | Editar (POST) | (ROL_MODIFICAR) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| RolController | Index (conv.) | (ROL_VER) | Por patente; ADMIN reservado; sin binding de familias/asignaciones | OK (código) |
| StockController | ActualizarPrecio (POST) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | AdministrarProveedores (conv.) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | AgregarProveedor (POST) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | CambiarEstado (POST) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | CambiarProveedorPrincipal (POST) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Crear (conv.) | (STOCK_CREAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Crear (POST) | (STOCK_CREAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Detalle (conv.) | (STOCK_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Editar (conv.) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Editar (POST) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | EliminarProveedor (POST) | (STOCK_MODIFICAR) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Index (conv.) | (STOCK_VER) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | Movimientos (conv.) | (STOCK_MOVIMIENTO) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | RegistrarAjuste (POST) | (STOCK_MOVIMIENTO) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | RegistrarIngreso (POST) | (STOCK_MOVIMIENTO) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| StockController | RegistrarSalida (POST) | (STOCK_MOVIMIENTO) | Operación por patente; sin autoridad desde IDs del formulario | OK (código) |
| TurnoController | Agenda (conv.) | (TURNO_VER) | Operación administrativa por patente | OK (código) |
| TurnoController | Cancelar (POST) | (TURNO_CANCELAR) | Operación administrativa por patente | OK (código) |
| TurnoController | CancelarPropio (POST) | (CLIENTE_TURNO_CANCELAR) | Cliente de turno; titular del vehículo al crear | OK (código) |
| TurnoController | ClienteAusente (POST) | (TURNO_MODIFICAR) | Operación administrativa por patente | OK (código) |
| TurnoController | Crear (POST) | (TURNO_CREAR; INGRESO_REGISTRAR si es atención inmediata, verificada en el servicio) | Operación administrativa por patente | OK (código) |
| TurnoController | Crear (GET) | (TURNO_CREAR) | Operación administrativa por patente | OK (código) |
| TurnoController | CrearPropio (POST) | (CLIENTE_TURNO_CREAR) | Cliente de turno; titular del vehículo al crear; sólo turnos programados (no admite atención inmediata) | OK (código) |
| TurnoController | Detalle (conv.) | (TURNO_VER) | Operación administrativa por patente | OK (código) |
| TurnoController | HorariosDisponibles (GET) | (TURNO_VER OR TURNO_CREAR OR TURNO_MODIFICAR OR CLIENTE_TURNO_CREAR) | Operación administrativa por patente | OK (código) |
| TurnoController | Index (conv.) | (TURNO_VER) | Operación administrativa por patente | OK (código) |
| TurnoController | MisTurnos (GET) | (CLIENTE_TURNO_VER) | Cliente de turno; titular del vehículo al crear | OK (código) |
| TurnoController | Propio (GET) | (CLIENTE_TURNO_VER) | Cliente de turno; titular del vehículo al crear | OK (código) |
| TurnoController | Reprogramar (POST) | (TURNO_MODIFICAR) | Operación administrativa por patente | OK (código) |
| UsuarioController | CambiarEstado (POST) | (USUARIO_DESACTIVAR) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| UsuarioController | Crear (conv.) | (USUARIO_CREAR) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| UsuarioController | Crear (POST) | (USUARIO_CREAR) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| UsuarioController | Detalle (conv.) | (USUARIO_VER) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| UsuarioController | Editar (conv.) | (USUARIO_MODIFICAR) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| UsuarioController | Editar (POST) | (USUARIO_MODIFICAR) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| UsuarioController | Index (conv.) | (USUARIO_VER) | ADMIN; CAJA sólo cuentas de clientes sin roles privilegiados | OK (código) |
| VehiculoController | CambiarEstado (POST) | (VEHICULO_MODIFICAR) | Operación administrativa por patente | OK (código) |
| VehiculoController | Crear (conv.) | (VEHICULO_CREAR) | Operación administrativa por patente | OK (código) |
| VehiculoController | Crear (POST) | (VEHICULO_CREAR) | Operación administrativa por patente | OK (código) |
| VehiculoController | Detalle (conv.) | (VEHICULO_VER) | Operación administrativa por patente | OK (código) |
| VehiculoController | Editar (POST) | (VEHICULO_MODIFICAR) | Operación administrativa por patente | OK (código) |
| VehiculoController | Editar (conv.) | (VEHICULO_MODIFICAR) | Operación administrativa por patente | OK (código) |
| VehiculoController | Index (conv.) | (VEHICULO_VER) | Operación administrativa por patente | OK (código) |
| VehiculoController | MisVehiculos (GET) | (CLIENTE_VEHICULO_VER) | Titularidad vigente del cliente | OK (código) |
| VehiculoController | ObtenerModelos (GET) | (VEHICULO_VER OR VEHICULO_CREAR OR VEHICULO_MODIFICAR) | Operación administrativa por patente | OK (código) |
| VehiculoController | Propio (GET) | (CLIENTE_VEHICULO_VER) | Titularidad vigente del cliente | OK (código) |

## Optimización y endurecimiento del módulo (rama `refactor/optimizacion-seguridad`)

- **Resolución de permisos por petición.** `PermisoService` (Scoped) resuelve el perfil de un usuario con una consulta de usuario/roles y **dos** consultas agrupadas sin seguimiento (familias activas y sus patentes), en lugar de una consulta por familia. El resultado se memoiza sólo en esa instancia (una petición): no hay caché entre peticiones, de modo que una revocación rige desde la petición siguiente. La memoria se descarta ante cualquier guardado (o guardado fallido) del contexto y **no se usa dentro de una transacción**, de modo que las revalidaciones transaccionales leen siempre el estado actual. El Composite (`FamiliaPermiso`/`PatentePermiso`/`RecorridoPermisos`) se conserva: sólo cambia cómo se cargan sus nodos.
- **Bypass de ADMIN (1.0).** Se conserva: un usuario activo con rol ADMIN vigente satisface cualquier verificación de patente. No es un permiso del catálogo ni se extiende: no altera ownership, reglas de negocio ni protecciones (último ADMIN, CLIENTE). Doce patentes sólo las obtiene ADMIN por familias (`AUDITORIA_VER`, `DASHBOARD_VER`, `FACTURA_ANULAR`, `GARANTIA_ANULAR`, `NEGOCIO_CONFIGURAR`, `ORDEN_ASIGNAR_MECANICO`, `REPORTES_VER`, `ROL_CREAR`, `ROL_DESACTIVAR`, `ROL_MODIFICAR`, `ROL_VER`, `SEGURIDAD_ADMINISTRAR`); una prueba SQL fija ese conjunto y que cada patente declarada en `[Permiso]` exista en el catálogo. CAJA no asigna mecánicos.
- **Patentes retiradas.** `DIAGNOSTICO_FINALIZAR`, `ENTREGA_REGISTRAR`, `PRESUPUESTO_APROBAR`, `PRESUPUESTO_RECHAZAR` y `STOCK_ALERTAS` no participaban en ninguna autorización (las decisiones de presupuesto del cliente usan `CLIENTE_PRESUPUESTO_APROBAR/RECHAZAR`). Se retiran del seed y, en bases ya sembradas, `InicializarSeguridad` las elimina junto con las familias `ALERTAS` y `ENTREGA` cuando quedan vacías. Catálogo final de una instalación nueva: 5 roles, 36 familias, 80 patentes, 82 asociaciones familia-patente y 22 rol-familia. Efecto sobre los permisos efectivos medido en una base aislada: CAJA 29→28, MECANICO 20→17, STOCK 18→17; ninguno gana permisos.
- **Email de acceso (SEG-17).** `UsuarioService.EditarAsync` ya no permite que CAJA (ni un dato de contacto) cambie el email de acceso: es también el destino de la recuperación de contraseña. El email de acceso de una cuenta CLIENTE no se modifica desde esa pantalla (se corrige el email de contacto o se emite una invitación al titular). Un ADMIN puede cambiarlo en cuentas internas dentro de una transacción Serializable: rota el `SecurityStamp` (invalida sesiones, códigos de verificación y enlaces de contraseña, todos ligados a stamp/email), invalida el enlace pendiente, audita `USUARIO_EMAIL_CAMBIADO` (sin valores) y avisa al email anterior fuera de la transacción. **Limitación:** no hay verificación del nuevo correo por su titular; hacerlo requeriría un flujo nuevo no incluido.
- **Alta de usuario (SEG-16).** `CrearAsync` confirma la transacción antes de enviar las credenciales. Si el envío falla, revierte el alta con una operación corta y la audita (`USUARIO_ALTA_REVERTIDA`), conservando el contrato anterior (sin cuenta huérfana, reintento posible). `AltaPersonalService` conserva su envío dentro de la transacción: queda pendiente.
- **Catálogo y arranque (SEG-02).** `InicializadorBD.DiagnosticarCatalogo` (sólo lectura) informa patentes obligatorias ausentes y obsoletas presentes al iniciar, también con `Arranque:ModoAceptacion=true` (donde el seed se omite deliberadamente y no se escribe). El seed es idempotente y transaccional.
- **Alta de personal (SEG-16).** `AltaPersonalService.CrearAsync` confirma la transacción antes de enviar las credenciales; si el envío falla ejecuta una operación **compensatoria** (no un rollback de la transacción original): elimina Persona, Usuario y roles recién creados sólo si el primer ingreso no se completó, y audita `USUARIO_ALTA_REVERTIDA`. Si la compensación misma falla, informa que la cuenta existe sin credenciales entregadas. Un correo ya recibido pese a un error SMTP queda inutilizado (la cuenta se elimina). `CrearAsync` de `UsuarioService` sigue el mismo criterio.
- **Roles de personal.** `PersonaService.QuitarRolAsync` rota el `SecurityStamp` de la cuenta afectada (revocación: cierra sesiones). Asignación y retiro conservan: sólo ADMIN, bloqueo del último ADMIN, CLIENTE no administrable, sin duplicados (clave compuesta) y auditoría `ROL_ASIGNADO`/`ROL_QUITADO`.
- **Consulta de roles y permisos.** `Usuario/Permisos` (ADMIN con `USUARIO_VER`, solo lectura) muestra rol → familias → patentes efectivas de los cinco roles y los permisos efectivos de una persona. No habilita crear ni editar roles, familias o patentes (`PoliticaSeguridadEstructural` sin cambios).
- **Auditoría.** `Auditoria/Index` agrega indicadores y gráficos (módulo, resultado, operación, usuario, día) calculados con el filtro activo y exportación `Pdf`/`Excel` (`AuditoriaArchivos`, hasta 5.000 eventos, texto neutralizado frente a fórmulas, resultados vacíos válidos). Mismo permiso `AUDITORIA_VER`. No se auditan los accesos denegados (no existe ese evento): limitación conocida.
- **Unicidad.** Índices únicos sobre `Nombre` de `Roles`, `Familias` y `Patentes`.

## Excepciones y equivalencias

- Account: Login valida credenciales; CompletarDatos y CambiarContraseña sólo reciben como autoridad el UsuarioId resuelto de Claims, verifican Usuario/Persona activos y conservan las validaciones existentes. Logout sólo cierra la cuenta actual. No hay patente funcional equivalente necesaria para operar la cuenta propia.
- Home: páginas públicas sin consultas de recursos funcionales.
- Dashboard: Index exige DASHBOARD_VER. Account/Inicio resuelve el destino según patentes efectivas; no se amplían permisos para permitir el Dashboard a otros perfiles. Esta actualización documental no certifica recorridos autenticados.
- Marca/Modelo: catálogos vehiculares. Consultas con VEHICULO_VER; selectores también admiten VEHICULO_CREAR/MODIFICAR; mantenimiento con VEHICULO_MODIFICAR.
- Calificación: no existe controller. ObtenerPorOrdenTrabajoAsync usa CLIENTE_ORDEN_VER y ownership; ObtenerTodasAsync usa ORDEN_VER y limita al mecánico; CrearAsync usa la nueva CLIENTE_CALIFICACION_CREAR, porque una consulta de orden no equivale a escribir una calificación. Conserva la regla de orden entregada, una calificación y titularidad vigente; agrega cliente de la OT e identidad desde Usuario. La nueva patente se asocia a MIS_ORDENES en el seed.
- Garantía: GARANTIA_VER_PROPIA ya existía; se agrega su asociación a MIS_ORDENES. No se concede la familia administrativa GARANTIAS al cliente.
- Evidencia: no existe controller. Lectura técnica con DIAGNOSTICO_VER; creación con ORDEN_MODIFICAR; ambas exigen asignación o ADMIN. El cliente consulta sólo evidencias publicadas a través de sus PresupuestoVersion, no el repositorio técnico completo.
- Stock: movimientos manuales requieren STOCK_MOVIMIENTO; un stock inicial no nulo también. ProcesarAprobacionIncrementalAsync es interno, revalida CLIENTE_PRESUPUESTO_APROBAR, ownership, estado y versión vigente, y lee los ítems persistidos. ReservarParaOrdenAsync es privado. Se conserva el cálculo incremental usando todos los EgresoOrdenTrabajo de la OT/repuesto.
- Agenda.ValidarDisponibilidadAsync y DominioVehicular.EsTitularActualAsync son auxiliares internos sin endpoint, usados dentro de operaciones autorizadas; las consultas públicas exigen patente.
- NotificacionService: consultas y marcado resuelven Persona desde Usuario activo y filtran ownership. Son operaciones de cuenta propia sin patente equivalente; no hay controller. NotificarAsync y EmailService.EnviarCorreoAsync son internos y se usan como efectos de operaciones autorizadas/observers; no hay endpoint de envío libre.
- PermisoService: infraestructura de autorización (consultas de patentes, administrador y usuario activo), no endpoints funcionales. El bypass ADMIN permanece limitado a usuarios y personas activos.

## Alcance de Services

Se revisaron todos los archivos de Services. Las operaciones funcionales públicas exigen solicitante y patente/ownership directamente o mediante el helper autorizado que invocan. Las operaciones auxiliares y de cuenta propia quedan detalladas arriba. El ciclo de vida de SessionManager se registra como singleton en DI; no equivale por sí solo a un Singleton GoF con construcción privada. AuditoriaService sí está implementado; su consulta exige AUDITORIA_VER.
- AccountService.cs
- AgendaService.cs
- CalificacionTrabajoService.cs
- DiagnosticoService.cs
- DominioVehicularService.cs
- EmailService.cs
- EvidenciaTrabajoService.cs
- FacturaService.cs
- GarantiaService.cs
- IngresoVehiculoService.cs
- MarcaService.cs
- ModeloService.cs
- NotificacionService.cs
- OrdenTrabajoService.cs
- PermisoService.cs
- PersonaService.cs
- PresupuestoService.cs
- ProveedorService.cs
- RolService.cs
- StockService.cs
- TurnoService.cs
- UsuarioService.cs
- VehiculoService.cs

## Comprobación

EF InMemory: 394 comprobaciones exitosas, incluyendo los nueve casos solicitados, positivos de ownership, usuario inactivo, calificación propia/ajena, proveedor por patente, bloqueo de cuentas con roles mixtos y rechazo de grafos de asignaciones. Se revisaron 151 acciones por reflexión, incluidas patentes y antiforgery en todos los POST.
El fixture reconstruye familias y patentes desde InicializadorBD sin ejecutar el inicializador, y utiliza UsuarioId distintos de PersonaId. Los registros de prueba existieron sólo en memoria. Estas comprobaciones no prueban concurrencia SQL ni el recorrido visual de pantallas.

## Pendientes operativos fuera del alcance de esta revisión

Validación final: `dotnet build MecaniCar360.sln --no-restore -t:Rebuild` terminó con **0 errores y 40 advertencias** de nulabilidad (CS8601, CS8602 y CS8618). `git diff --check` terminó con código 0; Git emitió avisos de normalización LF/CRLF, sin errores de espacios. No quedan usos de `Authorize(Roles = ...)` ni `User.IsInRole(...)` en Controllers/Services.

Los endpoints propios incorporados en Vehiculo/Turno/OrdenTrabajo y Garantia.Propia devuelven JSON con proyecciones explícitas. No se crearon sus vistas ni formularios. Persisten pantallas faltantes o incompletas de otros módulos; no se declara cerrado el recorrido funcional por UI.
Para que CLIENTE reciba las nuevas asociaciones, deberá ejecutarse el seed normal al iniciar la aplicación con su esquema actualizado. No se arrancó la aplicación después de estos cambios. Se detuvo la instancia del workspace que bloqueaba el build.


## Consulta y trazabilidad de auditoría — ampliación acotada

`AuditoriaController.Index/Detalle/Sesiones/Sesion` y sus consultas en `AuditoriaService` exigen `AUDITORIA_VER`. Por operación combina módulo, código estable, usuario, fechas, entidad/ID y resultado. Por sesión combina usuario, inicio UTC, estado y operación contenida. Ambas paginan en servidor (25 filas); operaciones y sesiones se listan en orden descendente; el detalle de sesión conserva la cronología ascendente. [Modelo, transición y cierre validado](auditoria-sesiones.md). No existen endpoints de edición o eliminación. El detalle expone únicamente los campos existentes, con escape Razor. No se agrega un requisito independiente de ADMIN ni se amplían permisos.

Los mantenimientos de Marca, Modelo y Vehiculo incorporan eventos CREADA/CREADO, MODIFICADA/MODIFICADO y ACTIVADA/ACTIVADO o DESACTIVADA/DESACTIVADO. Una edición idéntica no crea un evento. La creación obtiene el ID y registra la auditoría antes de confirmar la misma transacción; si existe una transacción del caso de uso, se conserva su propietario y no se confirma anticipadamente. El alta propia conserva su evento VEHICULO_PROPIO_CREADO sin duplicación. El actor se contrasta con la sesión; los rechazos no generan éxitos.

Descripción usa una lista explícita: nombre/estado de catálogos, MarcaId del modelo y referencias/Anio/Kilometraje/estado del vehículo. Patente, VIN y textos libres del vehículo se indican sólo como campos modificados, sin copiar valores. No se serializan entidades ni se registran credenciales. No es un historial universal de todas las propiedades.

Se conserva la entidad, el esquema, las fechas locales existentes y la cobertura DVH/DVV sin recalcular líneas base. Los eventos de sesión siguen usando contexto independiente y registran un error seguro si falla su escritura. Las pruebas sin SQL validan filtros, traducción relacional, permisos denegados, proyección, Razor, lista permitida y coordinación de guardados/transacciones con dobles; no acreditan por sí solas rollback ni integridad en SQL Server. Esas comprobaciones y la aceptación en navegador quedan pendientes de ejecución autorizada.

## Evidencia y límites de esta revisión documental

Revisión estática al 25/11/2026 sobre `c10d0ee`. Fuentes de auditoría: [entidad](../Models/Clases/Auditoria.cs), [servicio](../Services/AuditoriaService.cs), [controlador](../Controllers/AuditoriaController.cs), [listado](../Views/Auditoria/Index.cshtml) y [detalle](../Views/Auditoria/Detalle.cshtml). Los campos existentes permiten identificar actor, fecha, operación, entidad/ID y descripción; no existen columnas universales de antes/después. Las diferencias se describen explícitamente sólo en operaciones instrumentadas. No hay auditoría automática universal de cambios, ni debe atribuirse a esta consulta protección contra modificaciones SQL directas.

No se accedió a bases ni sesiones reales. Los permisos descritos se respaldan en código, no certifican la configuración efectiva de una instalación. CU-060 y AD05 requieren aceptación de filtros, paginación, detalle y denegación por URL con sesiones reales.


## Auditoría de accesos denegados (`ACCESO_DENEGADO`) y cierre de sesiones al quitar un rol

- **Alcance.** Sólo las denegaciones reales del borde HTTP (`PermisoAttribute`) generan el evento `ACCESO_DENEGADO` (módulo Seguridad, resultado `Rechazado`, entidad `Autorizacion`). Las consultas de menú y vistas (`PermisosVista`) no auditan. La descripción contiene el destino (`Controlador/Acción`) y las patentes requeridas; no incluye datos personales, parámetros ni contraseñas.
- **Crecimiento acotado.** Un evento por combinación usuario+destino cada 60 s (reserva atómica en memoria del proceso, podada una vez por ventana; se reinicia con la aplicación). No es un límite global: el total posible es usuarios × destinos por minuto, y con varias instancias de la aplicación cada una aplica su propia ventana. No hay política de retención ni borrado: es una limitación conocida; el volumen máximo por usuario es 1 evento/min/endpoint.
- **Fail-closed.** Si la auditoría falla se registra sólo el tipo de error y se libera la reserva; la denegación (403) se mantiene siempre.
- **Integración.** Aparece en filtros (módulo/operación/resultado), indicadores («Accesos denegados (autorización)»), gráficos y exportaciones PDF/Excel (hasta 5000 eventos, informado en pantalla y en los archivos). Protegido por DVH/DVV como el resto de `Auditorias`.
- **Decisión de seguridad de esta rama.** Quitar un rol rota el `SecurityStamp` de la cuenta: sus sesiones abiertas se invalidan en la siguiente petición y los permisos se revocan de inmediato (verificado en navegador y en pruebas SQL). Es deliberado: evita que una sesión conserve privilegios retirados.
- **Compensación de altas con fallo de correo.** `UsuarioService.CrearAsync` y `AltaPersonalService` guardan, dentro de la transacción del alta y leída de la base, una instantánea (`SnapshotAlta`) de lo confirmado: Persona (nombre, apellido, DNI, teléfono, correo, estado), Usuario (usuario, correo de acceso, `PasswordHash`, `SecurityStamp`, estado, primer ingreso), roles (identidad exacta, fechas de alta y baja, quien los otorgó) y la cantidad de eventos de auditoría y sesiones que mencionan la cuenta. La compensación relee todo bajo aislamiento Serializable, sin entidades rastreadas con valores obsoletos, y elimina **sólo si todo es idéntico**; una edición de otro administrador, un cambio de rol (aunque conserve el conteo), de estado, de credencial o de `SecurityStamp`, o cualquier actividad posterior la conserva. En ese caso se informa que la cuenta existe pero las credenciales no pudieron entregarse y que debe contactarse a un administrador. Una cuenta intacta se revierte por completo y permite reintentar.
- **Edición de usuarios y cambio del correo de acceso.** `UsuarioService.EditarAsync` abre una transacción Serializable y revalida **dentro de ella**, con datos recargados: permiso `USUARIO_MODIFICAR`, condición de administrador, alcance sobre la persona destinataria, rol CLIENTE vigente del destinatario, unicidad de usuario y de correo, y si el correo realmente cambia. El aviso al correo anterior usa el correo efectivamente reemplazado (leído tras la recarga) y se envía fuera de la transacción. `PermisoService` consulta el grafo de permisos sin seguimiento: así, una revocación confirmada por otro contexto se ve en la misma petición.
- **Exportación de auditoría consistente.** `AuditoriaService.ExportarAsync` calcula indicadores, gráficos y filas sobre la misma vista del conjunto filtrado. No usa un Id máximo (las transacciones reservan identificadores y confirman en distinto orden) ni aislamiento que bloquee a quienes auditan: compara la huella (cantidad e Id máximo del conjunto filtrado) antes y después de leer y repite hasta 5 veces; si no logra estabilidad devuelve un error para reintentar. Mantiene filtros, límite de 5.000 filas y autorización.

## Permisos individuales por persona (excepciones sobre la herencia por rol)

**Qué es.** Un administrador puede, para una persona con rol operativo (CAJA, MECANICO, STOCK), **denegar** una patente heredada o **conceder** una patente de una lista cerrada. Se guarda sólo la excepción (`PersonaPatentes`: persona, patente, efecto Permitir/Denegar, motivo, fecha, administrador); *heredar* es la ausencia de fila. Dos personas con el mismo rol pueden tener permisos efectivos distintos.

**Resolución (única, en `PermisoService`).** `efectivas = (patentes heredadas por Composite de los roles vigentes ∪ concesiones elegibles) − denegaciones`. La denegación prevalece sobre lo heredado y lo concedido. Las concesiones se **revalidan en cada resolución** con `PoliticaPermisosIndividuales`; sin rol operativo vigente no se aplica ninguna excepción. ADMIN (bypass) y CLIENTE quedan excluidos. Se conservan las optimizaciones: consultas agrupadas sin seguimiento, memoria por petición, sin memoria dentro de transacciones y sin caché persistente. La carga de excepciones es **una consulta adicional por petición** (medición en la guía SEGURIDAD-12).

**Política (`Services/PoliticaPermisosIndividuales.cs`).** Única fuente de verdad para servidor, resolutor e interfaz. Las 86 patentes están clasificadas; una patente **no clasificada no es concedible ni denegable**. Concesiones iniciales: `STOCK_VER` → CAJA; `CATEGORIA_VER` → CAJA y MECANICO; `NOTIFICACION_VER` → CAJA, MECANICO y STOCK (hoy ya heredada por todos los operativos: sin utilidad actual, se conserva para roles futuros). Administrativas, reservadas, de CLIENTE e inertes no se conceden. Inertes (compuerta ADMIN efectivo, sin efecto para un rol operativo): `STOCK_CREAR`, `STOCK_MODIFICAR`, `PERSONA_MODIFICAR`, `PERSONA_DESACTIVAR`; se conservan en el catálogo y en las familias (P5: no se retiran porque las consultan vistas y compuertas; retirarlas no aporta autorización y añade riesgo), pero no son configurables.

**Autoridad.** `USUARIO_PERMISOS_ADMINISTRAR` es una patente **reservada sin familia**: la autoridad real es `[AdminEfectivo]` + la patente, revalidados dentro de la transacción por `PermisosIndividualesService` (el bypass ADMIN la incluye, como a toda patente activa). Prohibido: autoedición, personalizar ADMIN/CLIENTE, conceder lo no elegible, saltar reglas de rol/titularidad/negocio (siguen aplicándose en cada operación). Cada cambio exige **motivo de 10 a 250 caracteres**, huella de concurrencia (los roles o excepciones cambiaron → se rechaza), máximo 50 cambios por lote y vista previa previa a guardar.

**Cambios de situación.** Retirar un rol revoca las concesiones que dejan de ser compatibles con los roles restantes (conserva las denegaciones; lo revocado no se reactiva al reasignar el rol); asignar ADMIN elimina todas las excepciones; desactivar la Persona revoca las concesiones y conserva las denegaciones; desactivar sólo la cuenta no cambia nada. Un rol desactivado deja inertes las excepciones por la revalidación del resolutor (las filas permanecen).

**Sesiones.** El SecurityStamp se rota **sólo** cuando el cambio reduce el acceso efectivo (denegación con efecto o revocación); una concesión pura o un cambio sin efecto no cierra sesiones. Evento `SESIONES_REVOCADAS_POR_PERMISOS`.

**Granularidad stock.** `STOCK_MOVIMIENTO` se dividió en `STOCK_MOVIMIENTO_VER`, `STOCK_INGRESO_REGISTRAR`, `STOCK_SALIDA_REGISTRAR` y `STOCK_AJUSTE_REGISTRAR`, verificadas **por operación** en controlador y servicio (`EjecutarMovimientoAsync` mapea tipo → patente); `STOCK_MODIFICAR` conserva la edición del repuesto y se añade `STOCK_PROVEEDOR_MODIFICAR` para las relaciones con proveedores. En bases existentes la división es una alta única, idempotente y autoverificada (`Data/DivisionPatentes.cs`): cada rol conserva exactamente sus operaciones; si no, se revierte el seed.

**Interfaz.** `PermisosIndividuales/Index` (enlaces desde Persona/Detalle, Persona/AdministrarRoles, Usuario/PersonaCuenta y Usuario/Permisos): filtros por módulo y estado, origen (rol · familia), resultado efectivo, avisos de dependencias, vista previa → confirmación con motivo, restablecer todo. La misma política decide qué opciones se ofrecen y qué acepta el servidor; lo no configurable se muestra como tal.


## Exclusividad del rol CLIENTE (regla de dominio y de seguridad)

**Regla (decisión expresa del dueño del producto):** una persona con el rol CLIENTE no puede poseer, simultáneamente, ningún otro rol (ADMIN, CAJA, MECANICO, STOCK ni cualquier rol interno futuro). La exclusividad vale también sobre el **historial** de asignaciones: retirar un rol no convierte a un cliente en empleado ni a un empleado en cliente. No existe conversión automática ni funcionalidad de conversión (fuera de alcance).

Implementación (capas):
1. **Regla única** `Data/ReglaExclusividadCliente.cs`: función pura `EsCombinacionIncompatible` y excepción `ExclusividadClienteException`.
2. **Guarda de persistencia** en `CoordinadorIntegridad.GuardarAsync` (todo guardado EF del sistema pasa por él): dentro de la transacción de guardado y bajo bloqueo `UPDLOCK,HOLDLOCK` de la fila de `Personas`, valida el historial completo de asignaciones cuando el guardado agrega o reactiva una; así cubre servicios, controladores, llamadas directas, POST manipulados y asignaciones concurrentes. No marca el contexto como fallido por integridad.
3. **Servicio de roles** (`PersonaService.CambiarAsignacionInternaAsync`): verificación previa con mensaje claro, rechazo sin cambios parciales y auditoría `ROL_ASIGNACION_RECHAZADA` (resultado «Rechazado»). CLIENTE nunca es asignable ni retirable desde la administración de roles; a una persona con CLIENTE no se le ofrece ningún rol interno (`AdministrarRoles` muestra el aviso).
4. **Autorización defensiva** (`PermisoService`): si por datos heredados una persona tuviera CLIENTE junto a otro rol, **no obtiene autorizaciones** (ni unión de roles, ni bypass ADMIN, ni excepciones individuales); tampoco cuenta como administrador efectivo ni como CAJA; la administración de permisos individuales la rechaza.
5. **Persistencia SQL (evaluada, no implementada):** un trigger sobre `PersonaRoles` exigiría marcarlo en el modelo EF (`HasTrigger`, cambia el snapshot, EF pasa a `OUTPUT INTO`), una migración y recalibrar las transiciones DVH/DVV ya validadas; la invariante es multifila y ya está protegida de forma transaccional por la guarda. Un `INSERT` SQL directo rompe además el DVH/DVV y se detecta en la verificación de integridad. Se deja documentado como endurecimiento opcional futuro.

Datos existentes: ver SEGURIDAD-12 §19 (consulta de sólo lectura sobre las bases). No se eliminan roles automáticamente ni se recalcula DVH/DVV; el procedimiento seguro de regularización es retirar la asignación indebida con el servicio de roles (la guarda permite retirar) y auditar.

Impacto en documentación académica (pendiente, **no** modificada): casos de uso de alta de personal/cliente y administración de roles (CU de gestión de roles, autorregistro e invitación), requerimientos de seguridad (RBAC con exclusividad), diagrama de dominio/clases (restricción Persona–Rol), diagramas de secuencia de asignación de roles y de alta de cliente, y las secciones de modelo de seguridad y reglas de negocio del informe.
