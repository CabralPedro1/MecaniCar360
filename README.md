# MecaniCar360

> **Estado de validación:** se comprueba en cada PR y en `master` ([GitHub Actions](.github/workflows/pruebas.yml)), no con números escritos a mano. `pruebas` compila y corre las pruebas sin base, las de JavaScript y las de navegador con pantallas aisladas. `pruebas-sql` crea bases descartables en SQL Server LocalDB, las actualiza desde la versión anterior con el arranque real y recorre los circuitos completos. **Quedan afuera** el arnés de concurrencia con identidad restringida, el E2E con navegador sobre la aplicación desplegada y el envío por un servidor SMTP real.

Proyecto académico de Ingeniería en Sistemas para la gestión de un taller mecánico. MecaniCar360 integra la atención al cliente, el trabajo técnico, los repuestos y el circuito administrativo en una aplicación web local.

Su objetivo es centralizar información que suele quedar dispersa entre reservas, registros de vehículos, presupuestos y cobros, conservando trazabilidad y acceso según las responsabilidades de cada usuario. La versión 1.0 está orientada a una entrega académica funcional y demostrable; no se presenta como un producto comercial ni como una instalación preparada para producción.

## Funcionalidades

- **Clientes y acceso:** alta presencial, autorregistro por correo, invitaciones, autenticación local y enlaces seguros de contraseña. Google OAuth fue retirado definitivamente; ADMIN inicial se activa por correo sin contraseña predeterminada.
- **Vehículos y turnos:** marcas/modelos de catálogo o excepciones manuales por vehículo; titularidad, agenda y reservas automáticamente Confirmadas. Cupos diarios y por horario, excepciones por fecha, cancelación, reprogramación y ausencias automáticas. Estados de turno: Confirmado (inicial), Finalizado (recepcionado), Cancelado y ClienteAusente; no existe un estado Pendiente ni confirmación manual.
- **Taller:** recepción, generación de órdenes de trabajo (OT), toma/asignación, diagnóstico e historial, evidencias, presupuestos versionados, aprobación/rechazo, reparación, semaforización informativa y entrega.
- **Stock:** repuestos, proveedores, precios de compra, lotes, ingresos, salidas, ajustes y movimientos. El alta de repuesto no genera existencias iniciales. ADMIN mantiene los catálogos y las compatibilidades informativas por modelo; se admiten presupuestos manuales y mixtos.
- **Turnos y servicios:** catálogo de servicios con precio que el cliente acepta al reservar, plazo máximo de reserva, ingreso sólo en el horario del turno y cambio de turno desde el portal.
- **Facturación y caja:** facturas y pagos parciales/totales, comprobantes en PDF (descarga o correo), anulación de facturas y pagos por ADMIN con motivo antes de la entrega, y cierre de caja con diferencia de efectivo. Los pagos son registros académicos, no una pasarela bancaria, y los comprobantes no son facturas fiscales.
- **Postventa:** garantías por ítem que pueden aplicarse en un ingreso posterior para no cobrar lo cubierto, calificaciones, y avisos automáticos por correo y portal: cambio o cancelación del turno, recordatorio el día anterior, vehículo listo e invitación a volver tras varios meses sin visitas.
- **Administración:** notificaciones, permisos individuales, auditoría, indicadores y reportes PDF, Excel y CSV.
- **Portal CLIENTE:** datos, vehículos, turnos, órdenes, presupuestos, facturas y garantías propios.
- **Operación técnica:** scripts de backup/restauración y herramienta de verificación/inicialización de integridad DVH/DVV.

Circuito principal: **cliente → vehículo → turno → recepción → OT → diagnóstico → presupuesto → decisión del cliente → reparación → factura → pago → entrega**.

## Perfiles

| Perfil | Responsabilidad |
|---|---|
| ADMIN | Administra personal, cuentas y asignación de roles existentes; la configuración estructural de roles/permisos no se expone en la interfaz; supervisa y puede asignar directamente una OT a un mecánico autorizado |
| CAJA | Registra clientes, vehículos, turnos y recepciones que generan OT; gestiona facturación, cobros y entrega. No asigna mecánicos |
| MECANICO | Toma voluntariamente órdenes disponibles sin asignar; trabaja sobre las OT autorizadas, con diagnóstico, evidencias, presupuesto y reparación |
| STOCK | Opera inventario, proveedores, existencias y movimientos; mantenimiento de fichas de repuestos y compatibilidades reservado a ADMIN efectivo |
| CLIENTE | Consulta y opera sobre sus recursos propios, decide presupuestos y gestiona su acceso |

La autorizacion se valida en servidor mediante patentes efectivas, estado de cuenta, titularidad y asignacion. ADMIN efectivo es obligatorio para asignar directamente; solo CLIENTE habilitado propietario puede decidir presupuestos. Ver [seguridad y autorizacion](docs/seguridad-autorizacion.md).

## Tecnologías y arquitectura

- C# y ASP.NET Core MVC sobre **.NET 8**, vistas Razor.
- **Entity Framework Core 8.0.2** y SQL Server.
- Bootstrap y jQuery locales, JavaScript y CSS; validación jQuery Unobtrusive.
- Cookies de autenticación, BCrypt.Net-Next 4.0.3, correo SMTP; Sin proveedor OAuth ni identidades externas en el modelo vigente.
- PDFsharp 6.2.4 para reportes y comprobantes; xUnit 2.9.2 para pruebas.

Las versiones de referencia están en [MecaniCar360.csproj](MecaniCar360.csproj) y en los proyectos de pruebas. Los controladores coordinan HTTP, los servicios contienen las operaciones de negocio y EF Core realiza la persistencia. Los cuatro patrones seleccionados para el requisito académico son Strategy, State, Composite y Observer. State modela los ocho estados de la orden de trabajo (`IEstadoOrden`, `EstadoOrdenBase` y un estado concreto por valor): cada estado define sus transiciones y capacidades, y los servicios conservan la autorización y las reglas económicas. Template Method aparece en el transporte de correo, pero no se contabiliza entre los cuatro. Facade, Memento y el Observer de notificaciones sin consumidor se retiraron; el Observer de correo funcional se conserva. No se requiere implementar Singleton GoF ni se alteraron los ciclos de vida de DI.

```text
Controllers/  Services/  Models/     # HTTP, negocio y modelos/DTO/ViewModels
Data/         Migrations/           # DbContext, integridad e historial EF
Attributes/   Helpers/ Middleware/  # Validaciones y controles transversales
Patterns/                          # Patrones de diseño
Views/        wwwroot/              # Razor y recursos locales
tests/                             # Suite principal y harness SQL aislado
scripts/      tools/Integridad/     # Backup, restore e integridad
docs/                              # Operación, seguridad, integridad, pruebas y casos de uso
```

## Requisitos y ejecución local

Se necesita el SDK .NET 8 (`net8.0`, EF Core 8.0.2; no hay `global.json`), SQL Server accesible y una base preparada con el esquema y la integridad correspondientes. Los procedimientos PowerShell y el harness documentados están orientados al entorno Windows local. Se requiere acceso al origen de paquetes para restaurar dependencias cuando no estén disponibles localmente.

1. Obtener el repositorio y abrir una terminal en su raíz.
2. Revisar [OPERACION-LOCAL-1.0.md](docs/OPERACION-LOCAL-1.0.md) y confirmar el destino de `ConnectionStrings:DefaultConnection`. Configurar valores privados mediante User Secrets en Development o variables de entorno, nunca en Git.
3. Para correo, configurar `Smtp`, `Invitaciones:UrlBase=https://localhost:7175`, `BootstrapAdmin:Email` y `BootstrapAdmin:OperadorSid`. No configurar Google: la integración fue eliminada. No se incluyen credenciales de prueba en este repositorio.
4. Compilar y, **sólo sobre una base existente preparada y autorizada**, iniciar en modo de aceptación:

```powershell
dotnet build MecaniCar360.csproj --configuration CierreB -p:UseAppHost=false -v:q
dotnet bin/CierreB/net8.0/MecaniCar360.dll --environment=Development --urls=https://localhost:7175 --Arranque:ModoAceptacion=true
```

Abrir `https://localhost:7175/Account/Login`. Usar el puerto sólo si está disponible; los enlaces de correo deben conservar un origen coherente con `Invitaciones:UrlBase`. Ctrl+C detiene ese host.

El modo de aceptación omite las migraciones, seeds y bootstrap automáticos del arranque, pero **conserva la verificación de integridad y abre conexión a SQL**. No es un modo global de sólo lectura: las operaciones de usuario, el worker de ausencias y ciertas consultas que revalidan vencimientos pueden escribir. Ante un bloqueo 503 de integridad, detener la aceptación y seguir el diagnóstico documentado; no recalcular verificadores para ocultar diferencias.

### Preparación de base de datos

El repositorio contiene la **migración consolidada** `20261217012633_InitialCreate` y las incrementales posteriores (`20261226003000_CatalogoServicios`: catálogo de servicios y servicio elegido en el turno; `20261226010000_AceptacionYAnticipacion`: aceptación del precio y plazo máximo de reserva; `20261227200000_AnulacionesYGarantiaAplicada`: anulación de facturas y pagos, y garantía aplicada al ingreso; `20261227210000_RecordatoriosAlCliente`: recordatorios automáticos; `20261227220000_CierresDeCaja`: cierres de caja), con su ModelSnapshot. Una instalación nueva crea el esquema completo con ellas y una base ya consolidada sólo aplica las que le faltan; el catálogo de seguridad lo siembra `InicializadorBD`, no la migración.

Antes de `Database.Migrate()` el arranque ejecuta un control del historial de migraciones (`Data/ControlHistorialMigraciones.cs`; se omite con `Arranque:ModoAceptacion=true`). Una base nueva migra; una base con historial de la serie anterior (`20260910030447_InitialCreate`) o ajeno se rechaza con `BaseIncompatibleException` antes de migrar, sembrar o recalcular integridad, sin modificar nada. Para usar una base anterior o recuperar la versión histórica (35 migraciones y transiciones DVH/DVV): `git checkout respaldo/pre-consolidacion-migraciones`.

Instalación nueva (destino confirmado y autorizado): base vacía, migración inicial con `dotnet ef database update` (el primer arranque **no** crea el esquema: la verificación de integridad previa exige tablas y línea base), backup verificado, línea base con `tools/Integridad inicializar`, y recién entonces arranque (seed/bootstrap) y `verificar`. Secuencia exacta en [operación local](docs/OPERACION-LOCAL-1.0.md), [integridad DVH/DVV](docs/integridad-dvh-dvv.md) y [backup/restore](docs/backup-restore.md). No usar los comandos de aceptación como instalador de una base vacía.

El arranque normal puede ejecutar migraciones e inicialización. La inicialización técnica `--sin-escrituras` confirma una ventana exclusiva: **no es una simulación**. No configurar `BootstrapAdmin:Password`: el bootstrap actual requiere destinatario explícito y crea ADMIN inactivo, sin contraseña utilizable. La emisión del enlace es una operación local privilegiada separada.

Los datos de cualquier instalación existente deben preservarse. Las menciones históricas a `TEST_CIERRE10_A123` no demuestran que ese registro exista hoy; relevar los datos protegidos de cada entorno antes de aceptar operaciones. No reinicializarla, limpiar fixtures ni cambiar cuentas para preparar una demostración sin autorización.

## Pruebas

Desde la raíz, ejecutar la suite principal excluyendo expresamente la integración SQL:

```powershell
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration CierreB -p:UseAppHost=false --filter 'FullyQualifiedName!~SqlTests&FullyQualifiedName!~SqlIntegrationTests' -v:q
git diff --check
```

El filtro excluye por convención de nombre: toda clase que abra SQL debe terminar en `SqlTests` o `SqlIntegrationTests`.

La suite combina validaciones unitarias, contratos, marcado, HTTP en memoria y metadatos EF, incluida la comparación modelo/snapshot sin abrir SQL. Las pruebas SQL locales son opcionales (variables en [operación local](docs/OPERACION-LOCAL-1.0.md)); GitHub las corre en cada PR sobre su propio LocalDB.

- [Suite y política de pruebas](docs/testing.md).
- [Harness de concurrencia SQL](tests/MecaniCar360.ConcurrencyTests/README.md): ejecutor y preparador independientes, fuera de la solución principal para evitar ejecuciones accidentales. Requiere base aislada y autorización específica.

## Estado de la versión 1.0

El circuito principal se prueba completo contra SQL Server en cada PR: presupuesto, reparación, factura, cobro, anulación y nueva emisión, cierre de caja, entrega, garantía y reingreso por garantía. El catálogo documenta **65 casos de uso: 61 de aplicación y 4 técnicos**, anteriores a las funciones de diciembre de 2026 (servicios, anulaciones, caja, comprobantes y recordatorios), que todavía no se incorporaron. Continúan pendientes la aceptación manual por perfiles y la comprobación visual en navegador.

Los resultados SQL se registran por campaña y filtro en el [README del harness](tests/MecaniCar360.ConcurrencyTests/README.md). No extrapolar cierres parciales a los 28 escenarios originales ni repetir campañas con claim consumido. B1 permanece como limitación: las barreras coordinan llamadas, pero no acreditan observación de espera efectiva en SQL Server. El antecedente de advertencias y su actualización se explican en [ADVERTENCIAS-1.0.md](docs/ADVERTENCIAS-1.0.md).

Las dos discrepancias P1 de asignacion y decision de presupuestos estan corregidas y versionadas. Las pruebas no SQL no sustituyen la aceptacion SQL/HTTP de operaciones completas y rechazos sin efectos.

## Documentación principal

| Documento | Contenido |
|---|---|
| [Operación local](docs/OPERACION-LOCAL-1.0.md) | Configuración, arranque y diagnóstico |
| [Seguridad y autorización](docs/seguridad-autorizacion.md) | Patentes, restricciones y evidencia disponible |

Los documentos distinguen inspección estática, pruebas automatizadas y ejecución real. Una compilación correcta no certifica por sí sola el circuito completo, los servicios externos ni el diseño responsive.

## Trabajo colaborativo

Trabajar en una rama por cambio, conservando primero cualquier trabajo local pendiente. Con árbol limpio y sin divergencias inesperadas:

```powershell
git fetch origin
git switch master
git pull --ff-only origin master
git switch -c feature/descripcion-breve
```

Antes de solicitar revisión: inspeccionar el diff y archivos nuevos, comprobar exclusiones/secretos, ejecutar build CierreB y suite no SQL cuando haya código; para Markdown, validar enlaces y `git diff --check`. SQL/E2E requieren autorización y destinos aislados; el E2E y la concurrencia no forman parte de los checks automáticos de la PR. Agregar archivos explícitos, sin artefactos ni evidencias privadas. Publicar la rama sólo con autorización y abrir un PR hacia `master` indicando problema, cambios, validaciones realmente ejecutadas y pendientes.

Un colaborador distinto del autor revisa y aprueba; resolver observaciones antes de integrar. `master` está protegida: exige PR, una aprobación, conversaciones resueltas, rama actualizada y el check `pruebas`.

Pruebas de navegador y su despliegue independiente: [E2E](tests/e2e/README.md). La aceptación manual sigue en su matriz; pruebas visuales sin referencias aprobadas no se consideran PASS.
