# Integridad DVH / DVV — BLOQUE 11B

## Alcance y límites

Tabla de cobertura actualizada desde `RegistroEntidadesProtegidas.Todas` (rama `refactor/optimizacion-seguridad`): **19 conjuntos**. Se incorporan `Familias`, `Patentes`, `RolFamilias` y `FamiliaPatentes` (las tablas que determinan los permisos efectivos); `Roles` y `PersonaRoles` ya estaban protegidas. Los campos y verificadores de las quince tablas previas no cambian. El texto histórico de este documento que menciona «doce» o «quince» conjuntos describe el estado en su fecha; el vigente es 19.

### Contrato transaccional del circuito de presupuesto

Referencia estática: `master`, `8e17456`, revisada el 27/10/2026. Este apartado explica el código; no acredita una prueba SQL de rollback o concurrencia.

- **Propietario de la transacción:** `Services/PresupuestoService.cs`, `DecidirAsync`, delega en `EjecutarAsync`. Este último inicia `Serializable`, bloquea la OT con `UPDLOCK, HOLDLOCK`, la refresca y ejecuta la operación. Ante resultado fallido hace rollback y limpia el tracking; ante excepción hace rollback, limpia y devuelve el conflicto reconocido o relanza. Guarda y confirma sólo si la operación termina correctamente.
- **Autorización y versión:** `DecidirAsync` comprueba CLIENTE habilitado propietario antes y dentro de la operación protegida mediante `ClienteDecisorAsync`. Valida OT en `EsperandoAprobacion`, presupuesto/versiones pendientes, última versión y posibilidad de edición. El helper de consulta `PropietarioAsync` conserva su excepción administrativa; no habilita decisiones.
- **Participación de stock:** `Services/StockService.Lotes.cs`, `ProcesarAprobacionIncrementalAsync`, exige una transacción `Serializable` existente y participa con el contexto compartido. No debe invocarse como una operación autónoma ni confirmar por su cuenta. Revalida versión/estado, bloquea inventario por repuesto en orden de ID y calcula consumo adicional descontando los egresos ya registrados para esa OT/repuesto. Puede consumir sólo lo disponible y devolver éxito con aviso de faltantes: no confundirlo con rechazo por falta de stock. Las operaciones manuales de stock usan `EjecutarStockAsync`, que sí es dueño de su transacción y rechaza una transacción previa.
- **Integridad:** `Data/MecaniCarContext.cs` deriva el guardado a `CoordinadorIntegridad.GuardarAsync`. `IntegridadTransactionInterceptor` adquiere el bloqueo global mediante `sp_getapplock` al iniciar la transacción, antes de devolver el control al servicio y de los bloqueos de negocio. El coordinador verifica las tablas protegidas afectadas, comprueba DVH originales, guarda y mantiene DVH/DVV en la misma transacción. La cobertura actual está limitada a las diecinueve tablas listadas abajo; OT y presupuesto no adquieren DVH por participar en este circuito.
- **Unidad de reversión:** decisión/fecha/actor/motivo de la versión, estado del presupuesto y OT, historial, movimientos y detalles de lote, existencias, auditoría, notificaciones persistidas dentro de la operación y verificadores afectados. Un fallo antes del commit no debe dejar una combinación parcial. Este resultado debe comprobarse con otro contexto en una prueba SQL autorizada; no queda demostrado sólo por leer los bloques try/catch.
- **Después del commit:** `EjecutarAsync` llama a `OrdenSubject.NotificarAsync` fuera de la transacción. Si falla, registra advertencia y comunica que el cambio ya fue guardado. Ese fallo no revierte el negocio confirmado. No extender la garantía de rollback a efectos externos o posteriores al commit.
- **Estados y validaciones:** `Patterns/State/OrdenStateService.CambiarEstado` impide cambiar una OT entregada y delega en el handler. No concentra todas las reglas: permisos, asignación, versión aprobada, horas, factura y pagos se comprueban en los servicios de negocio. Cambiar un handler no sustituye revisar `OrdenTrabajoService.IniciarReparacionAsync`, `FinalizarAsync`, `EntregarAsync` y `PresupuestoService.DecidirAsync`.

No cambiar el orden de bloqueos, introducir transacciones anidadas ni reutilizar un contexto fallido al mantener estos métodos.

La integridad detecta alteraciones de los datos y del conjunto de filas de las siguientes diecinueve tablas. No sustituye las restricciones, permisos SQL, auditoría ni backups. SHA-256 no es una firma autenticada: un atacante con control completo de la base que recalcule también los verificadores puede eludir este control.

El registro de `Data/Integridad/RegistroEntidadesProtegidas.cs` define explícitamente este orden de campos:

| Tabla | Campos, en orden |
|---|---|
| Usuarios | Id, Username, EmailLogin, PasswordHash, SecurityStamp, Activo, PrimerLogin, PersonaId, FechaCreacion |
| Personas | Id, Nombre, Apellido, Dni, Telefono, Email, Activo |
| Roles | Id, Nombre, EsRolCliente, FechaCreacion, Activo |
| PersonaRoles | PersonaId, RolId, FechaAlta, FechaBaja, OtorgadoPorUsuarioId |
| Familias | Id, Nombre, Descripcion, Activo, FamiliaPadreId |
| Patentes | Id, Nombre, Descripcion, Activo |
| RolFamilias | RolId, FamiliaId (clave compuesta) |
| FamiliaPatentes | FamiliaId, PatenteId (clave compuesta) |
| Facturas | Id, OrdenTrabajoId, PresupuestoOrigenId, PresupuestoVersionOrigenId, Estado, Total, Subtotal, TipoDescuento, DescuentoValor, MontoDescuento, FechaEmision, NumeroFactura, Observaciones, LinkPago, QRPago |
| FacturaItems | Id, FacturaId, Descripcion, Cantidad, PrecioUnitario |
| Pagos | Id, FacturaId, Monto, PagaCon, Cambio, FechaPago, MetodoPago, Estado, RegistradoPorUsuarioId |
| Repuestos | Id, SKU, Nombre, Marca, Modelo, Compatibilidad, CategoriaId, PrecioVenta, StockActual, StockMinimo, Activo, FechaCreacion |
| LotesRepuesto | Id, CodigoLote, RepuestoId, ProveedorRepuestoId, CantidadIngresada, CantidadDisponible, PrecioCompra, FechaIngreso |
| MovimientosStock | Id, RepuestoId, ProveedorRepuestoId, Cantidad, Fecha, Tipo, RealizadoPorUsuarioId, OrdenTrabajoId, Observaciones |
| MovimientosStockLote | MovimientoStockId, LoteRepuestoId, Cantidad |
| OrdenesCompra | Id, Numero, TipoDocumento, Estado, Fecha, ProveedorId, RegistradaPorUsuarioId, Total, Observaciones, FechaConfirmacion |
| OrdenCompraItems | Id, OrdenCompraId, RepuestoId, Cantidad, PrecioCompra, PrecioVenta |
| Auditorias | Id, UsuarioId, Accion, Entidad, EntidadId, Descripcion, Fecha, FechaUtc, Resultado, SesionAuditoriaId |
| SesionesAuditoria | Id, UsuarioId, RolesInicio, InicioUtc, CierreUtc, MotivoCierre |

La cobertura es parcial: Presupuesto, OrdenTrabajo, Garantia, Vehiculo, Turno, EvidenciaTrabajo, Notificacion, InvitacionCliente, AutorregistroCliente y RepuestoModeloCompatible no están protegidas por este bloque. Tampoco lo están propiedades de las entidades que no figuran en la tabla. No se incluyen navegaciones.

## Representación versión 1

`T(null) = N;`. Para cualquier valor no nulo: `T(valor) = V<longitud en bytes UTF-8>:<valor>;`. Se usa UTF-8 sin BOM, sin normalizar strings; vacío y null son diferentes. Enteros y enums se representan en decimal invariante; bool como 0/1; decimal como `0.00`; DateTime como `yyyy-MM-ddTHH:mm:ss.fffffff`, sin conversión de zona horaria. La precisión decimal corresponde al esquema actual. Cambiar precisión, campos o semántica requiere diseñar una nueva versión, no recalcular silenciosamente la existente.

DVH es SHA-256 hexadecimal mayúscula de `MC360|DVH|1|T(tabla)|T(campo1)|...`, con barras separadoras entre tokens. Incluye las claves. Se calcula desde valores leídos de SQL después del guardado, incluyendo identity, defaults, redondeo decimal y datetime2. PasswordHash y SecurityStamp participan pero nunca se imprimen en resultados o incidentes.

DVV utiliza hash incremental sobre `MC360|DVV|1|T(tabla)|T(cantidad)` seguido de cada clave y su DVH almacenado. Las claves compuestas aportan un token por componente. El orden es el ORDER BY numérico de la PK, no orden textual de IDs. Una tabla vacía tiene su propio DVV determinista. La verificación recalcula independientemente los DVH de los datos y el DVV del conjunto de claves/DVH almacenados.

`DVH` es propiedad sombra `varchar(64) NULL`, con CHECK de longitud y hexadecimal mayúscula. NULL permite la transición técnica, pero después de inicializar se considera `DVH_FALTANTE`. `DigitosVerificadoresVerticales` contiene una fila por tabla, versión, hash, cantidad y fecha UTC; no tiene DVH ni una FK polimórfica.

## Escrituras y transacciones

Las cuatro variantes SaveChanges del contexto delegan en el coordinador. Éste identifica tablas afectadas, incluidas cascadas de eliminación, verifica sus datos persistidos antes de escribir, ejecuta el guardado base sin aceptar cambios, lee los valores SQL, mantiene DVH y DVV mediante comandos internos y confirma únicamente si es dueño de la transacción. Respeta `acceptAllChangesOnSuccess=false` y no invoca SaveChanges recursivamente.

Un contexto que modificó una fila previamente cargada también debe conservar su DVH original: una escritura con snapshot obsoleto se rechaza como concurrencia. No se deben usar entidades desconectadas para sobrescribir filas protegidas sin cargarlas primero.

Todas las transacciones EF adquieren al comenzar `MecaniCar360:Integridad:Escritura:v1` mediante `sp_getapplock`, Exclusive, owner Transaction, timeout de 10 segundos. Se toma antes de los locks de negocio. Una transacción ajena sin esta marca se rechaza; TransactionScope no está soportado. Las lecturas de integridad mantienen locks de tabla hasta finalizar, incluyendo protección contra inserciones externas durante el cálculo.

Un fallo revierte toda la transacción, incluida una transacción del caller, y marca contexto/transacción como no reutilizables. No hace Clear del tracker ni permite confirmar después de un fallo. El caller debe descartar el contexto y reintentar la operación completa cuando corresponda.

El mutex serializa también transacciones EF de módulos no protegidos. Operaciones largas (por ejemplo SMTP dentro de una transacción) pueden causar esperas y timeout. No se permiten escrituras SQL directas, ExecuteUpdate o ExecuteDelete sobre tablas protegidas como vía alternativa de mantenimiento: se detectarán en una verificación posterior. La verificación no es vigilancia continua; se ejecuta al arrancar, técnicamente a demanda y antes de escribir las tablas afectadas. Una alteración externa posterior al startup puede verse en una lectura antes de su detección.

## Instalación e inicialización histórica

La migración `20261005195845_AgregarIntegridadDVHDVV` agrega solamente las columnas, checks y tabla de verificadores. No certifica los datos históricos. La herramienta independiente `tools/Integridad` no ejecuta el startup web, seed ni migraciones.

Procedimiento operativo, con aplicación y otros escritores detenidos:

1. Preservar y verificar un backup FULL con CHECKSUM de la base destino según BLOQUE 10. Conservar también evidencias físicas cuando corresponda. La ventana sin escrituras comprende backup, migración e inicialización.
2. Aplicar la migración aprobada mediante EF, fuera del arranque web. La factoría de diseño evita ejecutar el seed.
3. Ejecutar la inicialización explícita con la misma configuración externa y entorno de la aplicación:

   ```powershell
   dotnet run --project tools/Integridad/Integridad.csproj -- inicializar --proyecto . --backup "<ruta del backup accesible para SQL Server>" --confirmar-linea-base --sin-escrituras
   dotnet run --project tools/Integridad/Integridad.csproj -- verificar --proyecto .
   ```

4. Sólo habilitar la aplicación si la herramienta devuelve `INTEGRIDAD=Valida` y código de salida 0.

La herramienta exige un único backup FULL con CHECKSUM cuyo nombre de base coincida, y ejecuta RESTORE VERIFYONLY. Los flags son una confirmación del operador, no una prueba de que todos los escritores externos estén detenidos. No se pasan contraseñas por argumentos. User Secrets sólo se cargan con `ASPNETCORE_ENVIRONMENT=Development`; las variables de entorno conservan precedencia. El operador debe comprobar la base efectiva antes de ejecutar.

La inicialización requiere tabla DVV vacía y todas las columnas DVH sin inicializar. Lee todo el esquema requerido antes de escribir; crea los doce DVV, verifica y confirma dentro de una transacción. Rechaza una línea base existente o parcial. No existe endpoint web de recálculo. En una instalación sin datos se aplica el mismo procedimiento: inicializar tablas vacías antes del primer seed.

La base de desarrollo no fue migrada ni inicializada por esta implementación. El nuevo binario responderá 503 sobre el esquema anterior hasta realizar este procedimiento. No usar su arranque como mecanismo de actualización de la línea base.

## Transición de versión: cuando cambia la lista de columnas protegidas

El DVH se calcula sobre la **lista de campos** declarada en `RegistroEntidadesProtegidas`. Agregarle una columna a una entidad ya protegida invalida el verificador de todas sus filas históricas, y la inicialización no sirve para repararlo: rechaza una línea base existente, a propósito.

La migración `CategoriasComprasDescuentosYNegocio` es el primer caso. Agrega columnas a `Facturas`, `Pagos` y `Repuestos`, y suma dos entidades nuevas (`OrdenesCompra`, `OrdenCompraItems`) que todavía no tienen línea base. Para eso existe `transicionar`.

`RegistroEntidadesProtegidas.TransicionCompras` conserva **cómo estaban definidas esas entidades antes del cambio**. Sin ese dato no habría forma de probar que una fila histórica no fue adulterada antes de recalcular su verificador.

El procedimiento, con la aplicación y los demás escritores detenidos, es el mismo que el de inicialización salvo el tercer paso:

1. Backup FULL con CHECKSUM verificado de la base destino.
2. Aplicar **todas** las migraciones pendientes mediante EF, fuera del arranque web.
3. Ejecutar la transición y verificar:

   ```powershell
   dotnet run --project tools/Integridad/Integridad.csproj -- transicionar --proyecto . --backup "<ruta del backup>" --confirmar-transicion --sin-escrituras
   dotnet run --project tools/Integridad/Integridad.csproj -- verificar --proyecto .
   ```

4. Sólo habilitar la aplicación con `INTEGRIDAD=Valida` y código de salida 0.

**El orden importa:** primero todas las migraciones, después la transición. Una migración que escribe en una tabla protegida —`DatosHistoricosDeFacturasYPagos` rellena subtotales y limpia `PagaCon`— cambia valores sin tocar el DVH, así que la transición tiene que correr después de la última.

La operación, en orden:

1. Exige que ya exista una línea base. Una instalación nueva usa `inicializar`, no esto.
2. **Verifica toda la historia con la definición anterior.** Lo único tolerado es que las dos tablas nuevas no tengan DVV todavía. Si una fila no cierra, aborta sin escribir nada: no sirve para tapar una adulteración.
3. Recalcula DVH y DVV de las entidades cambiadas y crea la línea base de las nuevas.
4. Vuelve a verificar con la definición vigente y sólo entonces confirma la transacción.

Una versión futura que vuelva a cambiar columnas protegidas debe declarar su propia definición previa de la misma forma. La prueba `Transicion_NoDejaAfueraNingunaEntidadQueHayaCambiado` falla si alguien lo olvida.

## Startup, bloqueo e incidentes

El proceso comienza NoVerificada. Verifica esquema requerido y versión/DVH/DVV antes de ejecutar InicializadorBD. Si falla, no ejecuta seed y queda Comprometida; si pasa, ejecuta el inicializador normal con mantenimiento centralizado y vuelve a verificar antes de marcar Valida.

El middleware, anterior a autenticación y sesión, devuelve HTTP 503 para toda ruta cuando el estado no es Valida. Usa HTML fijo sin layout, acceso a usuarios ni estilos inline; muestra sólo mensaje genérico e ID de incidente. No hay bypass ADMIN ni recuperación web. La CSP existente permanece intacta.

Los incidentes no se escriben en Auditoria. Se almacenan como JSON privado fuera de SQL, por defecto `App_Data/Integridad`, excluido de Git; ubicación configurable mediante `Integridad:DirectorioIncidentes`. No admite una ubicación bajo wwwroot y rechaza directorios con enlaces/reparse points. Configurar ACL de sistema operativo para la identidad de la aplicación y operadores autorizados. Si el log no puede escribirse, el sistema sigue bloqueado y sólo informa el ID por stderr.

El registro contiene estado, timestamp UTC, versión, ID, entidad, clave numérica cuando corresponde y tipo. No contiene valores de negocio, hashes esperados/encontrados, credenciales ni datos completos. El estado Comprometida queda enclavado en el proceso; recuperarlo requiere intervención técnica y nuevo arranque verificado.

## Recuperación con BLOQUE 10

Preservar el incidente; detener el entorno comprometido; seleccionar backup; restaurarlo aisladamente mediante el procedimiento de BLOQUE 10; ejecutar la herramienta `verificar` sobre esa base; verificar también los archivos de Evidencias y su correspondencia. Sólo habilitar el entorno recuperado si ambas verificaciones pasan. Un backup SQL estructuralmente válido puede contener datos adulterados: VERIFYONLY no sustituye DVH/DVV. No inicializar ni recalcular sobre la base comprometida para hacer desaparecer el error.

## Validación

Ejecución de cierre del 05/10/2026: 65 verificaciones PASS en SQL Server Express 2022, sobre bases aisladas creadas para el bloque, sin adulterar desarrollo. Incluyeron inicialización con backup verificado, representación canónica, alteraciones externas, operaciones EF, rollback y transacciones externas, mutex concurrente/timeout, seed, gate HTTP real, logs privados y restore válido/adulterado. Las regresiones focalizadas de cuentas, PersonaRol, Stock, Factura/Pago y Auditoria también pasaron. `Database.HasPendingModelChanges()` devolvió false.

Mediciones orientativas en esa ejecución: INSERT + UPDATE de Persona, 636 ms; escritura conjunta de 100 auditorías, 125 ms; verificación completa posterior, 49 ms. No equivalen a pruebas de carga productivas ni garantizan esos tiempos con otra cantidad de datos. El timeout del mutex se probó manteniendo otra transacción abierta durante sus 10 segundos de espera. Se eliminaron las bases temporales al finalizar; los verificadores de prueba no forman parte de la aplicación.


## Compatibilidad informativa de repuestos — exclusión deliberada

La relación `RepuestoModeloCompatible` queda **fuera de DVH/DVV por decisión explícita del responsable**. No se modifica `RegistroEntidadesProtegidas`, su versión, los doce conjuntos protegidos, los campos históricos de Repuesto ni la línea base. Los textos Marca/Modelo/Compatibilidad de Repuesto se conservan y no se convierten automáticamente en relaciones.

La relación únicamente orienta la selección en presupuesto. No se consulta para aprobar versiones, consumir stock, reparar o facturar. Las mutaciones exigen ADMIN efectivo y STOCK_MODIFICAR en controlador y servicio; usan el wrapper Serializable de Stock, con el bloqueo global existente antes del bloqueo del repuesto. La PK compuesta (RepuestoId, ModeloId) impide duplicados y las dos FK Restrict conservan integridad referencial. No se agregan borrados en cascada.

Altas y bajas efectivas registran COMPATIBILIDAD_REPUESTO_AGREGADA / COMPATIBILIDAD_REPUESTO_RETIRADA mediante AuditoriaService.RegistrarOperacion: actor validado contra la sesión, RepuestoId como EntidadId y ModeloId en la descripción. La relación y la auditoría se guardan y confirman juntas; la auditoría sigue protegida por el coordinador existente. Repetir una solicitud que ya está satisfecha no agrega otra relación ni otro evento de cambio. Una excepción provoca rollback del wrapper.

**Limitación aceptada:** una modificación SQL directa de esta relación NO será detectada por DVH/DVV, ni existe obligación criptográfica entre sus filas y la auditoría. FK/PK, autorización, auditoría y backup no equivalen a esa detección. No recalcular la línea base para incorporar esta tabla. La atomicidad real y las carreras de alta/baja requieren una validación SQL aislada autorizada; las pruebas no SQL no las acreditan.

## Evolución de auditoría por sesión (validada y aplicada localmente)

La migración `20261204231347_AuditoriaPorSesionYOperacion` requiere una transición **distinta** de la de compras. `Auditorias` agrega tres campos protegidos opcionales; `SesionesAuditoria` agrega un conjunto protegido. La definición vigente contiene 15 conjuntos. El GUID usa representación canónica N; las representaciones de los tipos anteriores y la versión del algoritmo permanecen intactas.

`IntegridadService.TransicionarAuditoriaAsync` y el comando técnico `transicionar-auditoria` se validaron en SQL aislado y se ejecutaron sobre la base local autorizada el 05/12/2026 (27 migraciones, 15 conjuntos válidos). No repetirlos en una base ya transicionada. Exigen respaldo FULL con CHECKSUM verificado de la misma base, confirmación, ventana sin escrituras y contexto limpio. Verifican todos los conjuntos anteriores y Auditorias con su definición previa; rechazan sesiones/metadatos nuevos o una transición ya realizada. Bajo el bloqueo global, recalculan sólo Auditorias e inicializan el DVV de la tabla de sesiones vacía, verifican la nueva cobertura y confirman atómicamente. Un fallo revierte la transición; no se recurre a inicializar para ocultarlo.

No iniciar la aplicación nueva entre migración y transición. El Down rechaza datos nuevos o DVV de sesiones; después de la transición no constituye una reversión válida. Consultar el [procedimiento de validación aislada](auditoria-sesiones.md) antes de cualquier autorización de ejecución. Los resultados SQL históricos anteriores no validan esta evolución.

## Tablas de permisos (SEG-03, rama `refactor/optimizacion-seguridad`)

La migración `SeguridadCatalogoIntegridad` agrega la columna `DVH` y su CHECK a `Familias`, `Patentes`, `RolFamilias` y `FamiliaPatentes`, y crea índices únicos sobre `Nombre` de `Roles`, `Familias` y `Patentes` (las asociaciones ya eran únicas por su clave primaria compuesta). Es una migración incremental; **no** consolida las anteriores.

- **Instalación nueva:** `inicializar` cubre las 19 tablas, igual que antes.
- **Base existente:** requiere una transición **distinta** y explícita, `IntegridadService.TransicionarPermisosAsync` / comando `transicionar-permisos`. Exige backup FULL con CHECKSUM de la misma base, confirmación, ventana sin escrituras y contexto limpio. Antes de escribir verifica que las otras 15 tablas sigan intactas con su definición vigente (sólo tolera la falta de DVV de las cuatro nuevas), rechaza una línea base previa o parcial de esas tablas, calcula DVH/DVV **del estado actual** (no legitima ninguna otra modificación) y confirma atómicamente. Un fallo revierte todo.
- **Transiciones encadenadas (comprobado con bases reales de cada etapa):** las tres transiciones (`transicionar`, `transicionar-auditoria`, `transicionar-permisos`) comparten una misma lógica por etapas. Cada una verifica la historia con la definición **vigente en ese estado histórico** (las tablas cuya lista de campos cambió en etapas todavía pendientes conservan su definición previa; las tablas nacidas en etapas pendientes no se verifican porque no tienen línea base), rechaza si alguna tabla de la etapa o de las siguientes ya tiene DVV (no se admiten líneas parciales), tolera únicamente `DVV_FALTANTE` de esas tablas y exige que lo demás verifique intacto; luego escribe sólo los verificadores de su etapa. Orden obligatorio y precondiciones: respaldo FULL con CHECKSUM → `dotnet ef database update` → las transiciones que correspondan **en el orden** compras → auditoría → permisos (una base ya transicionada en una etapa omite esa etapa) → arranque normal. Resultado comprobado (bases descartables creadas con el código y las migraciones de cada commit histórico): desde antes de compras 12 → 14 → 15 → 19 DVV; desde antes de auditoría 14 → 15 → 19; desde antes de permisos 15 → 19; integridad válida en los tres casos. Los comandos intermedios terminan con código 1 porque la verificación posterior informa las etapas aún pendientes; es lo esperado. Con una alteración previa en una tabla protegida el comando se rechaza y no escribe.
- **Orden operativo:** respaldo → aplicar la migración → `transicionar-permisos` → recién entonces iniciar la aplicación normal. Entre la migración y la transición el arranque informa integridad comprometida (`DVV_FALTANTE`) y bloquea las peticiones con 503: es el comportamiento esperado, igual que en transiciones anteriores.
- **Resultado verificado de la transición (base descartable con el catálogo anterior, 15/12/2026):** antes de transicionar el comando rechaza la ejecución sin confirmación y con una alteración previa en las 15 tablas ya protegidas (0 DVV escritos); la ejecución real escribió 19 DVV y dejó la integridad válida; una segunda ejecución se rechaza (ya hay línea base). Con el arranque normal posterior se incorporó `ORDEN_CERRAR` (a CAJA y ADMIN, que es la única diferencia de permisos efectivos), se retiraron las patentes/familias obsoletas y se conservaron usuarios y roles. Las altas del catálogo y los retiros pasan por el coordinador y mantienen DVH/DVV.
- **Comando comprobado y significado de `--sin-escrituras`:** `dotnet run --project tools/Integridad/Integridad.csproj --configuration CierreB -- transicionar-permisos --proyecto . --backup "<bak FULL con CHECKSUM accesible para SQL Server>" --confirmar-transicion --sin-escrituras`, con la cadena de conexión de la base descartable en `ConnectionStrings__DefaultConnection`. `--sin-escrituras` **no** es una simulación: es la confirmación del operador de que existe una ventana exclusiva sin otros escritores (el servicio lo exige junto con `--confirmar-transicion`) y la ejecución **sí persiste** los DVH/DVV de las tablas nuevas (19 DVV en la prueba). Sin ambos indicadores el comando se rechaza sin escribir.
- **Retiro de patentes/familias obsoletas:** al iniciar sin `Arranque:ModoAceptacion`, `InicializadorBD.InicializarSeguridad` retira las patentes sin verificación en el código y las familias que quedan vacías. Esas escrituras pasan por el coordinador: mantienen DVH/DVV. Por eso la transición debe hacerse **antes** de ese arranque.
- **Alcance:** DVH/DVV detecta modificaciones, altas y bajas directas en SQL de estas tablas cuando se verifica. No es una firma autenticada: quien controle la base y recalcule los verificadores puede eludirlo. No sustituye permisos SQL, auditoría ni backups.

## AutorregistroCliente (fuera de DVH/DVV)

Registro de ciclo de vida del autorregistro público (vencimiento, recordatorio, cierre), como `InvitacionCliente`: no concede identidad ni permisos. La limpieza revalida contra datos protegidos (Usuario, Persona, PersonaRol y relaciones) y sólo elimina Personas sin cuenta ni relaciones; manipular la tabla sólo adelanta o demora el cierre de una Persona pendiente, con auditoría (`AUTORREGISTRO_*`, sin tokens). La eliminación de Persona pasa por el coordinador DVH/DVV. Ampliar la cobertura exigiría un procedimiento de transición.

## Cierre de órdenes y reintegros (15/12/2026)

- Los reintegros de material son movimientos `TipoMovimientoStock.ReintegroOrdenTrabajo` (valor 3, cantidad positiva, con `OrdenTrabajoId` y desglose por lote de origen). Entran en `MovimientosStock`, ya cubierta por DVH/DVV; la restricción `CK_MovimientosStock_TipoDatos` se amplió para admitirlos. No se amplió la cobertura ni se recalculó ninguna línea base.
- `CierresOrden`, `CierreOrdenItems`, `CierreOrdenMateriales` y la columna `Repuestos.Recuperable` **no** integran DVH/DVV (igual que OrdenesTrabajo y Presupuestos). La integridad de lo facturado y de los movimientos de stock sí se verificó (`IntegridadService.VerificarAsync`) al final de cada escenario SQL en base descartable.

## Excepciones individuales de permisos (`PersonaPatentes`) — etapa 4

- `PersonaPatentes` integra DVH/DVV (20 tablas protegidas). Clave `(PersonaId, PatenteId)`; DVH sobre `PersonaId, PatenteId, Efecto, Motivo, FechaUtc, OtorgadoPorUsuarioId` (el motivo forma parte del dato protegido). Restricciones de base: FK `Restrict` a Persona/Patente/Usuario, `CK_PersonaPatentes_Efecto` (1,2) y `CK_PersonaPatentes_Motivo` (≥10 caracteres con recorte).
- **Transición** (`transicionar-excepciones`, `IntegridadService.TransicionarExcepcionesAsync`): igual que las demás etapas, exige las dos confirmaciones del operador y backup verificado, **no sobrescribe** una línea base existente y se **rechaza si la tabla ya tiene filas** (no legitima datos previos). Cadena: …→ permisos (4 tablas) → excepciones (1 tabla) = 20 DVV. `Down` de la migración `PermisosIndividualesPersona` se rechaza si existe la línea base DVV (51002) o excepciones registradas (51003).
- El seed elimina las excepciones de patentes retiradas y las traslada al dividir una patente (nunca deja filas huérfanas); ambas operaciones pasan por el coordinador EF y se auditan.
- Corrección de documentación: el catálogo `Patente`/`FamiliaPatente` **no** integra DVH/DVV por sí mismo en el seed; las excepciones individuales sí.

## Garantías y limitaciones del mecanismo (SEG-13)

El algoritmo vigente se mantiene: DVH = SHA-256 de la fila serializada de forma canónica; DVV = SHA-256 incremental de la cantidad y de las claves y DVH de todas las filas de la tabla. **No usa clave** (no es HMAC ni firma).

**Qué garantiza.** Detecta, al verificar, que una fila protegida o el conjunto de filas de una tabla protegida cambió fuera del circuito de guardado del sistema (edición, alta o baja por SQL directo, restauración parcial o incoherente). Con una alteración detectada el sistema no continúa operando (arranque en 503) ni restaura ni recalcula nada por su cuenta.

**Qué no garantiza.** No autentica al autor: quien tenga permisos de escritura sobre la base y conozca el algoritmo (público en el código) puede alterar datos **y** recalcular DVH y DVV de forma coherente sin ser detectado. No protege contra un administrador de la base, contra el borrado completo de tablas y de sus verificadores a la vez, ni contra una alteración anterior a la creación de la línea base (queda "sellada" como válida). No sustituye restricciones, permisos SQL, auditoría ni copias de respaldo, y no ofrece no repudio ni confidencialidad.

**Fuera de cobertura.** Las tablas transitorias o de configuración operativa no son entidades protegidas: `IntentosAcceso` (bloqueo temporal por intentos fallidos), `CambiosEmailCliente` (solicitud vigente de cambio de correo), `EnlacesPasswordCliente`, `InvitacionesCliente`, `AutorregistrosCliente`. Los eventos relevantes de esos circuitos sí se registran en `Auditorias`, que está protegida.

**Decisión.** No se incorpora HMAC ni gestión de claves en este ciclo. Hacerlo cambiaría el algoritmo y exigiría una nueva línea base y una transición específica; queda fuera del alcance.

## Medición de rendimiento de la verificación (SEG-15)

Medición local en bases descartables (una máquina, SQL Server local, sin carga concurrente; instalación limpia con todas las migraciones). Filas sintéticas generadas por el coordinador (DVH/DVV mantenidos por el sistema). El arranque de la aplicación **no** forma parte de estas cifras.

| Filas protegidas (20 tablas) | Verificación completa (3 corridas, ms) | Lectura SQL + materialización (ms) | Cálculo DVH + DVV (ms) | Asignación por verificación (MB) |
|---|---|---|---|---|
| 239 (línea base de la instalación) | 84 / 7 / 6 (la primera incluye JIT y pool) | 3 | 0 | ~0 |
| 1.001 | 17 / 32 / 13 | 4 | 2 | 3 |
| 10.001 | 122 / 75 / 79 | 21 | 43 | 40 |
| 50.001 | 348 / 317 / 309 | 153 | 166 | 205 |

La verificación crece de forma aproximadamente lineal (~6 µs por fila a 50.000 filas); lectura y cálculo pesan de forma similar. No se detectó un problema que justifique cambios. Observación (una muestra por volumen, orientativa): una escritura protegida aislada tarda más a mayor volumen (~18 ms con 1.000 filas, ~158 ms con 10.000 y ~696 ms con 50.000) porque el coordinador relee la tabla afectada para mantener el DVV; es el costo del diseño y no se optimiza en este ciclo. No se midió CPU ni consumo máximo de memoria (el contador de working set de la corrida no se refrescó y se descartó). Evidencia: `evidencias-permisos-individuales/medicion_rendimiento_integridad_seg15.txt` (fuera del repositorio).
