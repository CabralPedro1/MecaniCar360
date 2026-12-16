# Auditoría por sesión y operación — cierre funcional validado

## Modelo y comportamiento

Se conserva `Auditoria` y `AuditoriaService`. No es un sistema universal de captura de cambios.

- `SesionAuditoria`: GUID, UsuarioId, perfiles al inicio, inicio UTC, cierre UTC opcional, motivo de cierre y DVH. FK a Usuarios con Restrict.
- `Auditoria`: conserva sus campos y Fecha local histórica; agrega FechaUtc, Resultado y SesionAuditoriaId opcionales. Los anteriores permanecen NULL, sin UPDATE ni sesiones inventadas. La FK compuesta sesión/usuario impide atribuir un evento a otro usuario. Las relaciones nuevas no eliminan en cascada.
- `Accion` conserva el código estable; `CatalogoAuditoria` lo clasifica y etiqueta sin reescribir historia. Desconocidos siguen visibles como Otros. Los códigos Google existentes sólo describen historia: la integración OAuth fue eliminada. Los logs técnicos no equivalen a eventos persistidos.
- La cookie autenticada/protegida contiene sólo el identificador de correlación, no un token de acceso adicional. Cada login genera una sesión independiente y su evento antes de emitirla. El validador exige sesión del mismo usuario sin cierre, además de los controles de identidad y SecurityStamp anteriores. Cookies anteriores sin correlación requieren volver a ingresar.
- La renovación por primer ingreso/cambio de contraseña conserva la correlación. Logout registra cierre y evento juntos, sin duplicación; si falla la persistencia, la cookie se cierra pero la sesión queda sin cierre registrado. Expiración, cierre del navegador y revocación no inventan un logout. Si falla emitir la cookie después de guardar el inicio, puede quedar una sesión sin cierre: no demuestra acceso posterior.
- UsuarioId y RolesInicio identifican al responsable/perfiles al iniciar; el nombre mostrado se consulta desde Usuario y no pretende ser un nombre histórico inmutable.
- Las operaciones autenticadas instrumentadas reciben la sesión desde el servidor. La comprobación de propietario y cierre se repite bajo el bloqueo transaccional de integridad antes de guardar. Procesos automáticos, activaciones por enlace, bootstrap e intentos fallidos pueden no tener sesión; no se atribuyen a una cookie ajena.
- Éxitos de negocio se insertan en sus transacciones existentes. `ORDEN_TOMADA` distingue toma voluntaria de `MECANICO_ASIGNADO`; `PRESUPUESTO_MODIFICADO` conserva cantidad de ítems y total antes/después. `FACTURA_EMITIDA` conserva subtotal, tipo/valor de descuento, monto descontado y total como descripción inmutable protegida, sin copiar la factura ni datos personales. No se reconstruyen importes históricos ausentes.

## Vistas verificables y límites

`/Auditoria/Index`: Por operación, filtros combinables por módulo, operación, usuario, fechas, entidad, ID y resultado. `/Auditoria/Detalle/{id}`: metadatos, descripción y enlace de sesión cuando existe.

`/Auditoria/Sesiones`: Por sesión, usuario, fechas UTC, cierre registrado/sin cierre y operación contenida. `/Auditoria/Sesion/{id}`: perfiles al inicio y cronología completa, incluso cuando se llegó mediante un filtro de operación.

Todos los GET y servicios exigen AUDITORIA_VER; no hay endpoints de edición/eliminación. Páginas de 25, orden estable por fecha e ID; listas descendentes y cronología de sesión ascendente. Filtros conservados en los enlaces. Razor escapa descripciones y datos. Listados responsive con región de tabla y encabezados accesibles.

Las fechas nuevas se muestran explícitamente en UTC; las anteriores, en su hora local histórica sin conversión supuesta. Los filtros inclusivos y el orden usan la fecha presentada por fila. No se afirma una cronología absoluta homogénea entre fechas de distintas bases horarias. Resultado NULL se muestra como no informado, no como éxito.

Dashboard no consulta ni muestra auditorías; mantiene los indicadores y el acceso autorizado al módulo. El GUID de correlación es visible sólo con permiso de auditoría y no se acepta como credencial del navegador.

## Persistencia y transición

[Script Up para revisión](../scripts/20261204231347_AuditoriaPorSesionYOperacion.sql). Migración preparada: `20261204231347_AuditoriaPorSesionYOperacion` (Up aditivo; columnas opcionales, tabla vacía, FK, CHECK e índices). Fue validada en copia SQL aislada y aplicada al entorno local autorizado el 05/12/2026, junto con la transición de 14 a 15 conjuntos. No debe repetirse en una base ya actualizada.

El CHECK de cierre exige fecha/motivo juntos y cierre no anterior al inicio. El CHECK del evento exige usuario/fecha UTC cuando hay sesión; Resultado admite Exito, Rechazado, Fallo o NULL histórico. Down rechaza sesiones, metadatos nuevos o DVV de sesiones para impedir pérdida de evidencia o una definición de integridad incompatible.

La transición de [integridad](integridad-dvh-dvv.md) sólo sirve sobre el esquema anterior de 26 migraciones, con transición de compras ya completada y verificable. Nunca ejecutarla contra otra etapa histórica ni usar inicializar como reparación.

## Procedimiento reproducible para otros entornos (requiere autorización separada)

1. Elegir una base **nueva independiente**, GUID propio y conexión explícita que no sea MecaniCar360, E2E ni ninguna campaña cerrada. Confirmar servidor/base/identidades antes de escribir; no reutilizar el harness ni claims anteriores automáticamente.
2. Preparar el esquema anterior `20261201020604_RestringeBorradoEnCascadaDeCompras` con binarios anteriores y datos ficticios de auditoría, usuarios y negocio. Verificar su DVH/DVV válido, conservar inventarios y un FULL COPY_ONLY CHECKSUM con VERIFYONLY y copia/hash. Detener host y escritores.
3. Revisar el script generado entre esa migración y la nueva. Aplicar **sólo** ésta en la base independiente; comparar IDs, valores históricos y nuevas columnas NULL. No iniciar el host aún.
4. Obtener otro backup FULL CHECKSUM verificado del esquema actualizado; ejecutar la transición explícita desde una consola técnica autorizada con conexión **aislada** temporal. Comandos de referencia (requieren destino y respaldo verificados; no ejecutar sobre una base ya transicionada):

```powershell
# Variables y rutas deben confirmarse previamente; nunca usar una conexión implícita de desarrollo.
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ConnectionStrings__DefaultConnection = $ConexionAisladaVerificada
dotnet run --project tools/Integridad/Integridad.csproj --configuration CierreB --no-build -- transicionar-auditoria --proyecto $RaizProyecto --backup $BackupAisladoVerificado --confirmar-transicion --sin-escrituras
dotnet run --project tools/Integridad/Integridad.csproj --configuration CierreB --no-build -- verificar --proyecto $RaizProyecto
```

5. Comprobar conservación histórica y los 15 DVV. Con dos navegadores/sesiones del mismo usuario, ejecutar acciones distintas, renovar cookie y cerrar una: la otra permanece independiente. Probar filtros/paginación/detalle, acceso denegado sin patente y dashboard sin eventos.
6. Validar FK/CHECK, carrera acción/logout, ausencia de duplicados y rollback de evento/negocio/verificadores ante fallo inyectado **en la base aislada**. Verificar integridad tras cada escenario y conservar evidencias, sin reintentos automáticos.
7. Ensayar Down sólo en otra copia independiente anterior a la transición y sin metadatos; comprobar el rechazo con datos nuevos y después de la transición. La recuperación posterior requiere restauración explícitamente autorizada, binarios compatibles y aceptación del punto de recuperación: no hay limpieza automática.

## Evidencia y alcance de las pruebas

Las pruebas sin SQL cubren creación/correlación/cierre idempotente, filtros en memoria y traducción SQL sin conexión, permisos con dobles de lectura, paginación, definición de integridad, serialización GUID, estructura Up/Down, compatibilidad histórica y renderizado Razor. Los dobles transaccionales comprueban que no se confirma tras fallos; **no prueban rollback real ni esperas por bloqueo de SQL Server**. La validación SQL y la aceptación específica en navegador se completaron según el registro de cierre siguiente. Estos resultados no equivalen a ejecutar la campaña general de Playwright.

## Verificación sin SQL de esta intervención

Compilación limpia CierreB: 0 errores y 0 advertencias. Suite .NET no SQL: 895 aprobadas, 0 fallidas y 1 omitida; `OnboardingSqlIntegrationTests` se excluyó mediante filtro y `FacturacionCircuitoSqlIntegrationTests` no se ejecutó por tener desactivado su opt-in SQL. Incluye 29 casos nuevos de auditoría; se conservaron y adaptaron expectativas existentes cuando cambió el contrato de evento o la cobertura protegida. Modelo actual y snapshot sin diferencias en la prueba de EF. Cuatro vistas Razor renderizadas sin iniciar Program, workers ni SQL. Ese resultado corresponde a la validación no SQL inicial; la aceptación específica posterior se registra a continuación.

Archivos de esta intervención (los cambios previos de decimales se conservan):

- `Controllers/AccountController.cs`
- `Controllers/AuditoriaController.cs`
- `Data/Integridad/CoordinadorIntegridad.cs`
- `Data/Integridad/RegistroEntidadesProtegidas.cs`
- `Data/Integridad/SerializadorCanonico.cs`
- `Data/Integridad/ValidacionSesionesAuditoria.cs`
- `Data/MecaniCarContext.cs`
- `Migrations/20261204231347_AuditoriaPorSesionYOperacion.Designer.cs`
- `Migrations/20261204231347_AuditoriaPorSesionYOperacion.cs`
- `Migrations/MecaniCarContextModelSnapshot.cs`
- `Models/Clases/Auditoria.cs`
- `Models/Clases/SesionAuditoria.cs`
- `Models/ViewModels/CatalogoAuditoria.cs`
- `Models/ViewModels/ComplementosViewModels.cs`
- `Models/ViewModels/DashboardViewModel.cs`
- `Models/ViewModels/SesionesAuditoriaViewModels.cs`
- `Program.cs`
- `Services/AuditoriaService.ConsultasSesiones.cs`
- `Services/AuditoriaService.Sesiones.cs`
- `Services/AuditoriaService.cs`
- `Services/DashboardService.cs`
- `Services/FacturaService.cs`
- `Services/IntegridadService.cs`
- `Services/OrdenTrabajoService.cs`
- `Services/PresupuestoService.cs`
- `Services/RecepcionAgendaService.cs`
- `Views/Auditoria/Detalle.cshtml`
- `Views/Auditoria/Index.cshtml`
- `Views/Auditoria/Sesion.cshtml`
- `Views/Auditoria/Sesiones.cshtml`
- `Views/Auditoria/_Eventos.cshtml`
- `Views/Auditoria/_Navegacion.cshtml`
- `Views/Dashboard/Index.cshtml`
- `docs/CASOS-DE-USO.md`
- `docs/auditoria-sesiones.md`
- `docs/integridad-dvh-dvv.md`
- `docs/seguridad-autorizacion.md`
- `scripts/20261204231347_AuditoriaPorSesionYOperacion.sql`
- `tests/MecaniCar360.Tests/AuditoriaRazorTests.cs`
- `tests/MecaniCar360.Tests/AuditoriaSesionesTests.cs`
- `tests/MecaniCar360.Tests/CatalogosExcepcionesTests.cs`
- `tests/MecaniCar360.Tests/OrdenTomaAtomicidadTests.cs`
- `tests/MecaniCar360.Tests/StockIdempotenciaTests.cs`
- `tools/Integridad/Program.cs`

## Cierre verificado del 05/12/2026

- Validación SQL aislada: 18 escenarios aprobados y 57 regresiones focalizadas aprobadas; migración 26→27, transición 14→15, concurrencia, rollback y recuperación. No demuestra observación directa de esperas por bloqueo SQL ni conservación de historia económica ausente en la copia inicial.
- Aplicación local autorizada: 27 migraciones, 15 conjuntos DVV válidos y 42 auditorías históricas conservadas, con respaldos previos e intermedio FULL COPY_ONLY CHECKSUM y VERIFYONLY. No se ejecutaron seeds. El hash físico del respaldo no se obtuvo por restricciones NTFS; VERIFYONLY no sustituye una restauración.
- Aceptación en Chromium sobre copia aislada: nueve comprobaciones de sesiones, consultas, filtros, paginación, detalles, autorización y dashboard; después, cuatro escenarios de eventos aprobados: ORDEN_TOMADA, MECANICO_ASIGNADO, PRESUPUESTO_MODIFICADO y FACTURA_EMITIDA. La aprobación del presupuesto se realizó mediante el CLIENTE propietario activado por el flujo normal.
- Factura de prueba: subtotal 2500,00; descuento porcentual 10 % (250,00); total 2250,00. Un único evento de emisión, usuario y sesión correctos, detalle económico histórico comprobado en Por operación y Por sesión. Integridad final válida y 42 auditorías originales idénticas.
- Se utilizó un perfil local temporal separado del runner E2E, con autenticación normal, SMTP simulado y worker de ausencias desactivado. El runner y sus controles de identidad no se modificaron. La captura temporal del enlace se eliminó y el host se detuvo. No se incorporan credenciales, cookies, trazas, capturas, respaldos ni perfiles temporales a Git.
- Evidencia privada bajo `%LOCALAPPDATA%/MecaniCar360/Evidencias/`: `AuditoriaSQL-27951af462ca4e2682bf3c849b31a326`, `AplicacionAuditoria-20261205`, `AceptacionLocalAuditoria-20261205`, `AuditoriaCuatroEscenarios-20261205` y `AuditoriaFacturaDescuento-20261205`. Los informes y manifiestos permiten localizar los resultados; no están disponibles en un clon del repositorio.

**Estado:** fase 4 de auditoría funcionalmente cerrada en este alcance. No certifica aceptación general del taller, SMTP real, todos los perfiles o todos los eventos existentes. La nueva autenticación requiere volver a iniciar sesión si la cookie anterior no tiene correlación. Antes de iniciar en otro entorno, validar esquema e integridad y aplicar el procedimiento técnico sólo con autorización; no usar el arranque web para migrar o reparar una base existente.

## Permisos individuales: eventos

`PERMISO_INDIVIDUAL_CONCEDIDO`, `PERMISO_INDIVIDUAL_DENEGADO`, `PERMISO_INDIVIDUAL_RESTABLECIDO` (uno por patente: persona, configuración anterior y nueva, efecto efectivo antes/después y motivo; actor = administrador autenticado), `PERMISO_INDIVIDUAL_REVOCADO` / `PERMISO_INDIVIDUAL_ELIMINADO` (limpieza del sistema al retirar un rol, asignar ADMIN, desactivar la persona o retirar una patente), `PERMISO_INDIVIDUAL_RECHAZADO` (intento rechazado tras acreditar autoridad) y `SESIONES_REVOCADAS_POR_PERMISOS` (sólo ante reducción efectiva). `CATALOGO_PATENTE_DIVIDIDA` registra la división de una patente del catálogo.
