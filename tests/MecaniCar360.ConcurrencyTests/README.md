# Concurrencia SQL aislada — A1, A2, A3 y recepción

## Estado y límites

Infraestructura para SQL Server real. **La campaña SEC-01/02/05/08 de 24 casos fue aprobada el 04/11/2026**, según el registro de cierre al final. Los 28 escenarios originales mantienen su estado separado: no quedan acreditados por esta campaña.
Objetivo: pruebas funcionales con ejecuciones concurrentes coordinadas. **B1 permanece abierto**:
no se acredita mediante observación del servidor la contención efectiva por un bloqueo SQL.
Compilar no ejecuta el preparador ni los tests. No hay pruebas estructurales sustituyendo estos escenarios.
No se registra ninguno de estos proyectos en la solución existente para evitar ejecución accidental.
Se necesitan autorización posterior, dos identidades Windows y validación de permisos por el administrador SQL.

No utilizar `MC360_INTEGRATION_12C1`: esa suite antigua exige la base de desarrollo.
No ejecutar el host web, el factory de diseño ni herramientas EF con configuración implícita.

## Guard y separación de identidades

Sólo `MC360_CONCURRENCY_CONNECTION` suministra la cadena. No se leen JSON, User Secrets ni DefaultConnection.
`MC360_CONCURRENCY_RUN_ID` debe ser GUID no vacío, minúsculas, formato N.
Instancia exacta: `BOOK-JKTL5UI49E\CABRALPEDRO`.
Base exacta: `MecaniCar360_Concurrency_<RUN_ID>`; se rechazan desarrollo, bases de sistema,
aliases, AttachDBFilename, FailoverPartner, UserInstance, credenciales SQL, MARS y transacciones ambientales.
Se exige `Enlist=False`; pooling queda deshabilitado. Cada conexión comprueba SERVERPROPERTY y DB_NAME.

Preparación: identidad con CREATE DATABASE, capacidad de aplicar el esquema en la base nueva,
crear extended properties, BACKUP DATABASE y RESTORE HEADERONLY/VERIFYONLY. SQL Server debe
tener permiso de escritura en su directorio de backup predeterminado. No se conceden permisos automáticamente.
El preparador sólo acepta `prepare --confirm-create-isolated`, se detiene ante base existente y
no borra/repara una preparación parcial. Una ejecución fallida requiere inspección; usar otro GUID
no elimina ni autoriza eliminar los restos de la anterior.

Ejecución: **otra identidad Windows**, con CONNECT y SELECT/INSERT/UPDATE/DELETE en las tablas
de esta base, más VIEW DEFINITION de esta base para comprobar todas las FK. No db_owner,
CONTROL/ALTER DATABASE, CREATE TABLE, BACKUP DATABASE ni permisos administrativos de servidor.
No acceso a `MecaniCar360` (comprobado con HAS_DBACCESS). El DBA debe revisar también roles/grants
heredados; el guard no reemplaza una identidad restringida. No usar un login sysadmin para los tests.
sp_getapplock se conserva con su principal público y recurso productivo, de ámbito de base.

El preparador marca el GUID y ORIGINAL_LOGIN mediante extended properties sólo al terminar.
El runner comprueba ambas marcas y que la identidad sea distinta. Una tabla **exclusiva del harness**,
`dbo.MC360ConcurrencyExecution`, creada sólo por el preparador, recibe un claim único por GUID.
Una segunda ejecución/proceso contra la misma base falla por PK: no se reutiliza silenciosamente.
Esa tabla no forma parte del modelo productivo ni de sus migraciones/DVH.
El runner no contiene comandos CREATE/DROP/RESTORE ni llama a Migrate/EnsureCreated/EnsureDeleted.

## Preparación (NO ejecutar sin autorización)

Desde una consola de la identidad de preparación, en la raíz del repositorio:

```powershell
$env:MC360_CONCURRENCY_RUN_ID = [guid]::NewGuid().ToString('N')
$basePrueba = "MecaniCar360_Concurrency_$env:MC360_CONCURRENCY_RUN_ID"
$env:MC360_CONCURRENCY_CONNECTION = "Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=$basePrueba;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False"
dotnet run --project tests/MecaniCar360.ConcurrencySetup/MecaniCar360.ConcurrencySetup.csproj --configuration CierreB -- prepare --confirm-create-isolated
```

Secuencia: verificar destino/ausencia → CREATE de esa base → migraciones existentes → FULL COPY_ONLY
CHECKSUM y VERIFYONLY → InicializarAsync con backup propio → ArranqueIntegridad/seed/bootstrap
ficticio pendiente, sin contraseña, con BootstrapAdmin:Email exclusivo example.invalid → verificación persistida del bootstrap/integridad/migraciones/modelo → marca de preparación.
Nunca se imprime contraseña, hash o stamp. `sin-escrituras` expresa una ventana exclusiva,
**no** un dry run: inicializar DVH/DVV escribe. No se recalcula baseline entre pruebas.
Los archivos de incidentes van a TEMP/base/integrity, nunca a los directorios productivos.

Después el DBA concede los permisos mínimos a la identidad de ejecución sobre **esta base exacta**.
No ejecutar comandos genéricos de grants desde la aplicación. No cambiar el propietario a la identidad runner.

## Ejecución posterior

En otra consola bajo la identidad restringida, reutilizar exactamente el GUID generado (no generar otro):

```powershell
$env:MC360_CONCURRENCY_RUN_ID = '<GUID_N_DE_LA_PREPARACION>'
$basePrueba = "MecaniCar360_Concurrency_$env:MC360_CONCURRENCY_RUN_ID"
$env:MC360_CONCURRENCY_CONNECTION = "Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=$basePrueba;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False"
$env:MC360_CONCURRENCY_EXECUTE = '1'
dotnet test tests/MecaniCar360.ConcurrencyTests/MecaniCar360.ConcurrencyTests.csproj --configuration CierreB --filter 'Category=SqlConcurrency' --logger 'console;verbosity=normal'
```

Sin opt-in las pruebas quedan omitidas. Destino/identidad inválidos fallan, no se consideran omitidos
ni un rechazo funcional correcto. No hay limpieza automática; conservar base y manifiestos para diagnóstico.

## Fixtures

Cada caso crea ADMIN, dos MECANICO y CLIENTE completo/habilitado ficticios, catálogo y tres vehículos
con titularidad. Etiqueta `TEST_CONCURRENCY_<GUID>`, correo example.invalid, passwords sólo en memoria.
Prerrequisitos y estados históricos se disponen mediante EF SaveChanges y DVH/DVV, sin SQL directo
de negocio: no se está probando onboarding en esta suite. Incluye invitación consumida ficticia para
representar correo verificado. No se invoca correo, Google ni SMTP y no se reutiliza ADMIN del seed.
Turnos pasados para ausencia se disponen como fixtures, sin alterar relojes ni reglas productivas.
La OT se crea mediante el servicio real de recepción. Las operaciones concurrentes llaman servicios reales.
Manifiestos sin credenciales: TEMP/base/manifests. Los turnos creados por las reservas se localizan
por ClienteId/etiqueta del manifiesto. No se borran fixtures ni backups.

## Escenarios implementados (28 casos, todavía NO ejecutados)

| Casos | Criterio persistido |
|---|---|
| 2 reservas: último cupo / mismo vehículo | Un ganador; mensaje exacto del rechazo; cupo/duplicación, historial y auditoría correctos |
| 4 toma/toma o toma/asignación, ambos ganadores posibles | Una asignación, destinatario correcto, una auditoría, estado pendiente |
| 10 transiciones en ambos órdenes | Confirmar/cancelar y confirmar/recepción pueden producir dos éxitos seriales; restantes rechazan al perdedor conforme a las reglas |
| 2 recepción precargada contra cancelación/ausencia | Contexto conserva Confirmado antes de recepción; recarga provoca rechazo; snapshot persistido idéntico |
| 10 rollback (alta, toma, confirmar, ausente, recepción × dos puntos) | Excepción inyectada exacta, DML alcanzado o precommit alcanzado, todas las filas y verificadores iguales al snapshot inicial |

Las lecturas de resultado usan un tercer contexto y conexión. Cada escenario verifica DVH/DVV y
todas las FK declaradas mediante anti-joins de sólo lectura; se exige visibilidad de metadatos completa.
El snapshot de rollback ordena filas JSON de todas las tablas y compara SHA256 en memoria sin imprimir contenido.
No compara contadores IDENTITY (SQL Server no los revierte), que no son registros parciales.

## Coordinación y límites conocidos

Paralelismo xUnit entre casos deshabilitado. El primer participante se pausa mediante TaskCompletionSource
en una lectura del turno/OT con transacción activa (ya obtuvo mutex DVH). El segundo anuncia
TransactionStarting; se libera al primero y se esperan ambas tareas. No hay Thread.Sleep.
Se comprueba que los contextos/conexiones son distintos y que el competidor no terminó antes de intentar
su transacción. La señal TransactionStarting **no demuestra** que SQL ya esté esperando sp_getapplock:
ver esa espera concreta requiere instrumentación SQL adicional; no se afirma que esté implementada.
El comando sp_getapplock productivo es ADO.NET directo y no atraviesa DbCommandInterceptor.

Gates: 5 segundos; operación: 30 segundos; mutex productivo: 10 segundos. No se aumenta el timeout
ni se habilitan retries. Bajo carga, una barrera puede fallar: se reporta como fallo, nunca PASS.
No se promete ausencia global de deadlocks; los escenarios deben ejecutarse después en SQL real.

### B2: evidencia de escritura y rollback

`WriteEvidence` captura un snapshot leído por SQL antes de SaveChanges y lo compara con otro
después, usando la misma conexión y transacción de la operación. Exige `result > 0`, cambios
persistidos visibles dentro de esa transacción y la misma identidad de transacción. Los valores
y digests quedan sólo en memoria. No basta con que se ejecute el interceptor.

Fallo 1: `SavedChangesAsync`, después de acreditar DML y antes del mantenimiento DVH de ese guardado.
Fallo 2: `TransactionCommittingAsync`, exige además un cambio de las filas DVV respecto del inicio
y una verificación DVH/DVV válida dentro de la misma transacción, sin abrir otra ni recalcular baseline.
Si falta evidencia se lanza un error de infraestructura, distinto de la excepción inyectada esperada:
la prueba falla. Después del rollback, un contexto independiente compara todas las filas con el
snapshot anterior, incluidos estado, historial, auditoría y verificadores, y verifica integridad.

### B3: terminación obligatoria de participantes

Ante fallo o timeout se cancela cooperativamente la barrera y las siguientes operaciones EF
mediante un interceptor exclusivo del harness. Esto no cancela un comando ADO.NET directo ya en
curso: no se promete cancelación del `sp_getapplock` productivo. Se liberan las barreras y se espera
un máximo adicional de 30 segundos a que **ambas tareas estén en estado terminal**.
Se recogen las excepciones originales, fallos y cancelaciones del drenaje; ninguno se convierte
en rechazo funcional válido ni se descarta silenciosamente.

Si no terminan, se escribe `TEMP/base/ABORTED-NO-REUSE.txt` y se aborta todo el test host con código 2
mediante `Environment.Exit`, sin ejecutar verificaciones finales ni otros escenarios. El claim SQL
de ejecución única ya consumido también impide reutilizar la base desde otro proceso/equipo. Si no
puede escribirse la marca local se informa explícitamente y se aborta igualmente. No se intenta
escribir en SQL mientras hay participantes potencialmente activos. El servidor podría seguir
finalizando operaciones o su rollback al desconectarse el proceso: la base queda descartada para nuevas
pruebas y requiere inspección posterior autorizada. No hay limpieza automática.

Sólo después de comprobar terminación se disponen los contextos y se ejecutan verificaciones finales.
La terminación forzada aparecerá como ejecución abortada, nunca como suite aprobada.

## Validación sin SQL

```powershell
dotnet build tests/MecaniCar360.ConcurrencySetup/MecaniCar360.ConcurrencySetup.csproj --configuration CierreB -p:UseAppHost=false
dotnet build tests/MecaniCar360.ConcurrencyTests/MecaniCar360.ConcurrencyTests.csproj --configuration CierreB -p:UseAppHost=false
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration CierreB -p:UseAppHost=false --filter 'FullyQualifiedName!~OnboardingSqlIntegrationTests'
git diff --check
```

No ejecutar `dotnet test` sobre el proyecto nuevo durante la fase de preparación de código.
Pendiente: validación real de permisos, backups, seed, fixtures, barreras y todos los resultados SQL;
observación DMV/XEvents de esperas; pruebas de carga prolongada. No sustituirlas por el resultado del build.

## SEC-05: idempotencia manual (12 casos SQL aprobados el 04/11/2026)

`SqlConcurrencyTests.StockIdempotencia.cs` agrega 12 casos opt-in: ingreso, salida,
ajuste positivo y negativo, por tres recorridos (primera operación/reintento/conflicto,
carrera de clave idéntica y rollback precommit con reintento). Filtro específico para
una futura ejecución autorizada: `Security=SEC05`. No ejecutar toda la campaña por defecto.

Reutiliza guard, claim, Race, drenaje, snapshots, WriteEvidence/FailBeforeCommit y
verificación DVH/DVV/FK. Los fixtures exclusivos agregan STOCK, proveedor, oferta,
repuesto y dos lotes; la salida exige OT aprobada, sin cierre ni factura. La restitución
positiva identifica el lote y respeta su cantidad ingresada. Los saldos iniciales
se preparan mediante EF, no representan movimientos históricos ejecutados por el test.

Se verifican FIFO, saldo, desglose, una fila de idempotencia/movimiento/auditoría,
destinatarios de stock bajo y ausencia de notificaciones en ingresos/restituciones.
Snapshots independientes exigen cero cambios por reintento, conflicto o rollback,
incluyendo verificadores. No se recalcula la línea base. La excepción inyectada sólo
es válida en rollback; errores/timeouts en operaciones normales o carreras fallan.
La limitación B1 permanece: coordinación no equivale a observar espera en SQL.

Pendiente: base aislada preparada con las 21 migraciones e identidad ejecutora
restringida, autorización y ejecución real. No hay limpieza automática ni cambios
a MecaniCar360; conservar los fixtures para diagnóstico hasta autorizar su retiro.

## Campaña conjunta SEC-01/02/05/08 — 24 casos (SQL aprobado el 04/11/2026)

SEC-01: 2 casos de diagnóstico. SEC-02: 2 casos de reparación/finalización.
SEC-05: 12 casos de movimientos manuales. SEC-08: 8 casos nuevos en
`SqlConcurrencyTests.CorreosCuenta.cs`, etiquetados `Security=SEC08`:

1. Contraseña: emisión, supresión pública/autenticada, token intacto y reemisión.
2. Contraseña consumida: espera conservada, auditoría de consumo y nueva emisión.
3. Carrera entre emisión autenticada y recuperación pública: un envío/fila.
4. Fallo de transporte: invalidación, supresión y recuperación tras el intervalo.
5. Invitación: supresión, conservación, reemisión e invalidación del enlace anterior.
6. Carrera de invitaciones: un envío/fila y auditoría de emisión única.
7. Fallo de invitación: invalidación/auditoría, supresión y posterior reemisión.
8. Recuperación elegible/inactiva/inexistente: misma vista pública; cero efectos
   adicionales para las solicitudes inactivas/inexistentes (acción MVC directa,
   no prueba del pipeline HTTP ni de tiempos de respuesta).

Cada caso instancia su propio ConcurrencyEnvironment, capturador de correo y
Data Protection efímero. El transporte sobrescribe EnviarMensajeAsync: no abre SMTP.
Tokens y contraseñas sólo en memoria; no se incluyen en mensajes de aserción,
logs o manifiestos. Se cuentan advertencias/errores sin conservar su contenido,
para detectar fallos SQL que el contrato público pudiera convertir en respuesta neutra.

Los intervalos vencidos se preparan mediante FechaCreacion y EF sobre registros
identificados por el fixture; no se altera el reloj ni la política productiva.
Los snapshots se toman después de terminar envío e invalidación, con contextos
independientes. Se verifican DVH/DVV/FK sin inicializar la línea base. No se migra
el test monolítico de onboarding ni se cambia su opt-in/destino.

Para una futura ejecución AUTORIZADA, usar una sola invocación/ensamblado/proceso:

```powershell
$filtro = 'Category=SqlConcurrency&(Security=SEC05|Security=SEC08|FullyQualifiedName~Diagnostico_InicioUnico|FullyQualifiedName~Reparacion_EntidadPrecargadaNoRepiteTransicion)'
dotnet vstest $dll "/TestCaseFilter:$filtro" "/ResultsDirectory:$resultados" '/Logger:trx;LogFileName=SEC01-SEC02-SEC05-SEC08.trx'
```

Requiere variables MC360_CONCURRENCY_* correctas, identidad restringida validada,
binarios actualizados, claim vacío y autorización explícita. El resultado esperado
es 24 aprobadas, ninguna fallida ni omitida. No se garantiza orden de métodos;
los fixtures son independientes y el paralelismo entre casos permanece deshabilitado.
No iniciar otra invocación contra la misma base. Conservar TRX, TEMP/base/manifests,
marcas de aborto si existen, base y backup. No hay limpieza automática.

Límites: SMTP real, navegador, antiforgery/rate limiting HTTP y latencias no quedan
acreditados por estos casos SQL. Las pruebas no SQL de EmisionCorreoCuentaTests
conservan esa cobertura HTTP simulada. B1 (sin observación directa de espera SQL)
permanece explícito. Una base preparada puede utilizarse si sigue sin claim y
con el esquema vigente; esta adaptación no añade tablas, permisos ni migraciones.

## Cierre de la tercera campaña — 04/11/2026

Campaña `b6693ea9b36f469eb13d130aee029d56`, base aislada `MecaniCar360_Concurrency_b6693ea9b36f469eb13d130aee029d56` en `BOOK-JKTL5UI49E\CABRALPEDRO`. TRX inspeccionado: **24 ejecutadas, 24 aprobadas, 0 fallidas, 0 omitidas**; 24 nombres, IDs de prueba e IDs de ejecución únicos, sin inconsistencias entre definiciones y resultados, errores, timeouts ni abortos. Duración inicio/fin: **49,822 segundos**. Código de salida **0 informado por el operador**, no acreditado independientemente por el TRX.

| Hallazgo | Casos aprobados |
|---|---|
| SEC-01 (2) | `Diagnostico_InicioUnico`, precargado false/true |
| SEC-02 (2) | `Reparacion_EntidadPrecargadaNoRepiteTransicion`, finalizar false/true |
| SEC-05 (12) | `StockIdempotencia_PrimeraReintentoYConflicto`, `StockIdempotencia_Concurrente` y `StockIdempotencia_RollbackAntesCommit`, cada uno con Ingreso/Salida/Positivo/Negativo |
| SEC-08 (8) | `CorreosCuenta_IntervaloPersistido`: PasswordSupresion, PasswordConsumido, PasswordConcurrente, PasswordFallo, InvitacionSupresion, InvitacionConcurrente, InvitacionFallo y RespuestaNeutra |

TRX local (no versionar datos ni artefactos):
`C:\ProgramData\MecaniCar360-Pruebas\b6693ea9b36f469eb13d130aee029d56\resultados\SEC01-SEC02-SEC05-SEC08-b6693ea9b36f469eb13d130aee029d56.trx`

SHA-256: `41107FBF1AD4A1C7F5C50F87D89982EC9BC68E7168254F95D03DD340902FE80C`.

Evidencia revisada: TRX de 35.505 bytes, 56 manifiestos JSON sin marca de aborto en el directorio inspeccionado, 152 archivos de binarios coincidentes con inventario/tamaños/SHA-256, y registros de preparación en `preparacion` junto a `resultados`. La versión ejecutada incluye cambios locales sin commit: el HEAD por sí solo no identifica el paquete; conservar `head.txt`, `git-status.txt`, `source-sha256.csv` y `package-sha256.csv`.

Antecedentes conservados, no sustituidos por este PASS:

- Primera campaña `1ed16434fba445a4b88acf61e9cba946`: fallo del fixture por `CK_InvitacionesCliente_Vigencia`; corregida la duración exacta de 48 horas y su preparación temporal. No se pudo inspeccionar íntegramente su carpeta de resultados durante este cierre.
- Segunda campaña `7351835e0e8f480daf41b597a10252a8`: TRX con 6 aprobadas y 18 fallidas por interpretación vacía de JSON en `SnapshotAsync`; TRX anterior presente. Se corrigió el helper de pruebas, sin alterar producción. Sus resultados parciales siguen siendo antecedentes, no PASS global.

No se verificaron los respaldos ni se consultaron bases durante la revisión documental. Conservar bases, claims, backups y evidencias; ninguna campaña ejecutada puede reutilizarse.

Este cierre acredita únicamente los 24 escenarios seleccionados y sus aserciones persistidas/integridad. **No cierra D3/AC14 ni los 28 escenarios originales. B1 continúa abierto:** coordinación no demuestra observación de espera por bloqueo SQL ni ausencia universal de deadlocks. No acredita navegador, SMTP real, OAuth, carga prolongada ni aceptación integral. SEC-08 usa transporte simulado; sus acciones MVC no sustituyen el pipeline HTTP. Los pendientes descritos antes de este registro son antecedentes de implementación en lo cubierto por estos casos; los demás permanecen pendientes.


## Activación ADMIN — antecedentes de implementación

Estado vigente: ver el [cierre ADMINACT](#cierre-adminact-20261110). Los antecedentes siguientes conservan el alcance y los límites de la implementación.

El preparador usa `bootstrap-<RUN_ID>@example.invalid`, nunca SMTP ni User Secrets.
Antes de marcar PREPARED, un contexto independiente comprueba usuario único inactivo,
PasswordHash nulo, PrimerLogin, persona/rol ADMIN, enlace invalidado de 10 minutos,
auditoría de creación y DVH/DVV. Es comprobación de creación exitosa persistida;
**no acredita rollback de la creación del bootstrap**.

`SqlConcurrencyTests.ActivacionAdmin.cs` agrega 11 variantes `Security=ADMINACT`:

- Activar y repetir: contraseña BCrypt, cuenta activa, PrimerLogin completado,
  SecurityStamp distinto, token consumido, auditoría única; repetición sin cambios.
- Dos consumos coordinados: un éxito y un rechazo exacto, conexiones independientes.
- Rollback tras DML y antes de commit: excepción inyectada específica, escritura
  comprobada, snapshots persistidos iguales después; DVH/DVV en precommit.
- Vencimiento exacto a 10 minutos mediante TimeProvider fijo, sin dormir ni cambiar Windows.
- Contraseña de 73 bytes rechazada sin cambios.
- Token CLIENTE generado por el servicio real con transporte simulado rechazado por ADMIN.
- Token ADMIN rechazado por validación/restablecimiento CLIENTE.
- Token sustituido en el fixture: el anterior no se consume.
- ADMIN existente activo o suspendido con credencial: activación rechazada sin cambios.

Cada caso crea una identidad única y verifica integridad/FK; no usa el ADMIN del seed.
Los tokens sólo existen en memoria y filas hash, nunca en TRX/manifiestos/logs.
La preparación de enlaces es un fixture con los helpers puros de hash/marca productivos:
**no es emisión ni reemisión real**. No se fabrica la capacidad `Autorizacion`, no se
invoca `EmitirLocalAsync` mediante bypass y no se eleva al ejecutor restringido.

### Validación privilegiada separada pendiente

El comando local exige SID autorizado y Windows elevado; el runner prohíbe privilegios
administrativos. No pueden fusionarse bajo la misma identidad. Quedan pendientes pruebas
separadas del comando/servicio de emisión autorizado con correo simulado: primera emisión,
espera de 60 segundos, reemisión, fallo SMTP y su invalidación. También quedan pendientes
rollback de la creación inicial y preservación por el seed de un ADMIN legado como única
cuenta. Los 11 casos no deben presentarse como cobertura de esas operaciones.
No ejecutar el comando actual para ensayarlo: utiliza el transporte SMTP configurado.
La integración privilegiada simulada necesita una preparación específica revisada; no
se sustituye por pruebas de fixtures ni se desactiva la autorización de producción.

### Ejecución futura, únicamente tras autorización y preflight

Requiere base NUEVA y GUID nuevos, preparada con estos binarios; no reutilizar campañas
anteriores ni claims. Conceder permisos mínimos por separado y verificar desde la sesión
real de MC360Runner identidad, destino, falta de acceso a MecaniCar360 y claim 0.
No se han creado bases, concedido permisos ni desplegado binarios en esta implementación.
Desde esa sesión, con las tres variables MC360_CONCURRENCY_* explícitas y verificadas:

```powershell
# Comando futuro; NO ejecutado. Un proceso, sin paralelismo externo ni reintentos.
dotnet test tests/MecaniCar360.ConcurrencyTests/MecaniCar360.ConcurrencyTests.csproj --configuration CierreB --no-build --filter 'Category=SqlConcurrency&Security=ADMINACT' --logger 'trx;LogFileName=ADMINACT-<GUID_N>.trx' --results-directory '<carpeta privada de resultados nueva>'
```

Usar las rutas de binarios efectivamente desplegados si MC360Runner no accede al repositorio.
Conservar TRX, inventario/hash de binarios y evidencia sanitizada de preflight. B1 permanece:
coordinación de participantes no demuestra observación de espera SQL en el servidor.

<a id="cierre-adminact-20261110"></a>
## Cierre SQL ADMINACT — 10/11/2026

Campaña `ebb89c23f9114c978d3e6b6030c6cd72`, ejecutada una única vez desde MC360Runner
sobre la base aislada `MecaniCar360_Concurrency_ebb89c23f9114c978d3e6b6030c6cd72`.

**11 ejecutadas, 11 aprobadas, 0 fallidas, 0 omitidas; código de salida 0**, confirmado
en el archivo de salida y en `estado.json`. TRX con 11 nombres, identificadores de
prueba y de ejecución únicos, 11 definiciones y entradas concordantes; sin errores,
timeouts ni abortos. Duración de consola: 28 segundos; intervalo inicio/fin del TRX:
29,086 segundos. Claim final consultado en modo de solo lectura: 1, con el GUID esperado.
Esta campaña no se reutiliza.

Casos aprobados de `ActivacionAdmin_PersistenciaAislada`:
`ActivarYRepetir`, `Concurrente`, `RollbackDml`, `RollbackCommit`, `Vencido`,
`PasswordInvalida`, `TokenClienteEnAdmin`, `TokenAdminEnCliente`, `TokenSustituido`,
`AdminExistenteActivo` y `AdminExistenteSuspendido`. Acreditan las aserciones
implementadas de consumo único, rollback, contraseña, SecurityStamp, auditoría,
rechazos sin cambios y mantenimiento de DVH/DVV y relaciones.

Evidencia local, no incorporada al repositorio:
`C:\ProgramData\MecaniCar360-Pruebas\ebb89c23f9114c978d3e6b6030c6cd72\resultados\ADMINACT-ebb89c23f9114c978d3e6b6030c6cd72.trx`

SHA-256 del TRX:
`107936F31774BCAF4BD1D3B999A7B30B944EFEAA6779F02E8742F77C4993DF8F`.

`estado.json` informa `ErrorEjecucion=null` y `ErroresEvidencias=[]`.
Los 8 archivos inventariados conservan tamaño y SHA-256; los 152 binarios coinciden
con su inventario. No se encontraron marcas de aborto en las evidencias copiadas.
No se verificaron nuevamente el backup ni el TEMP original de MC360Runner.

**Pendientes:** emisión y reemisión local privilegiada con transporte simulado,
rollback del bootstrap inicial, preservación de administradores por el seed,
SMTP real y navegador. La sustitución de token del fixture no prueba reemisión
privilegiada; los casos de ADMIN existente prueban rechazo de activación, no el seed.
**B1 sigue abierta:** no se observó directamente la espera por bloqueos SQL.
Este cierre no amplía el cierre SEC previo, no cierra D3/AC14 ni los 28 escenarios
originales y no acredita la aceptación funcional integral.

## Cupos de recepción: casos pendientes

`SqlConcurrencyTests.CuposRecepcion.cs` agrega ocho variantes, **compiladas pero no
 ejecutadas**, con `Category=SqlConcurrency` y `Security=CUPOS`:

- Último cupo diario entre dos reservas de distintas franjas (1).
- Bloqueo de fecha concurrente con una reserva (1).
- Ausencia concurrente de Confirmado/Pendiente: una transición, historial y auditoría (2).
- Recepción dentro de tolerancia contra revisión de ausencias, en ambos órdenes (2).
- Reducción de cupo, conservación/reprogramación, cancelación o eliminación de excepción (2).

Se consultan resultados desde otro contexto y se verifica integridad sin recalcularla.
Se conserva el mecanismo Race existente: no acredita observación directa de la espera por
bloqueos (B1). Los fixtures de recepción manual se ubican cinco minutos antes del reloj
actual, dentro de la tolerancia; los casos de vencimiento preparan explícitamente 35 minutos.
La ejecución supone reloj/zona de la agenda correctos y duración menor a la tolerancia
para esos fixtures. No se modificaron controles de identidad, privilegios ni claim.

Filtro exclusivo propuesto: `Category=SqlConcurrency&Security=CUPOS` (8 variantes).
No ejecutar todavía: requiere preparación autorizada de una base aislada nueva con las
**22 migraciones**, incluyendo `20261116192945_ConfigurarCuposRecepcion`, y los controles
previos habituales. No reutilizar campañas, binarios desplegados ni claims anteriores.
No se preparó ninguna base ni se desplegaron binarios en esta implementación.


## Catálogos y excepciones de vehículo — campaña preparada, NO ejecutada

Esta sección no modifica ni reabre los cierres SEC, ADMINACT o CUPOS. La migración
objetivo es `20261120023415_ExcepcionesVehiculoCompatibilidadRepuestos`; el esquema
anterior termina en `20261116192945_ConfigurarCuposRecepcion` (22 migraciones).
No se crean bases al compilar. **Todos los comandos SQL siguientes requieren
una autorización posterior; no se ejecutaron durante esta implementación.**

### Destinos e identidades

Instancia única: `BOOK-JKTL5UI49E\CABRALPEDRO`.

| Finalidad | Base propuesta, todavía no creada |
|---|---|
| Migración y campaña funcional | `MecaniCar360_Concurrency_c968d4d8ac84438f8a6ce0f5db746d51` |
| Reversión independiente | `MecaniCar360_Concurrency_f496d76a68ba42c3ba6c37c285cb7265` |

El segundo identificador no reemplaza al primero. Ambos deben seguir inexistentes
al comenzar; el preparador aborta si existen, sin reintentar ni borrar restos.
Preparación/reversión: consola real de `BOOK-JKTL5UI49E\cabra`, con autorización SQL
para CREATE DATABASE y DDL/DML/backup exclusivamente en los destinos nuevos. La
identidad SQL efectiva puede ser la cuenta Microsoft vinculada. Ejecución funcional:
consola real de `BOOK-JKTL5UI49E\MC360Runner`, distinta de la preparadora, sin acceso
a MecaniCar360 ni privilegios administrativos. No se utiliza DefaultConnection,
User Secrets, el host web, SMTP ni datos copiados de la base principal.

### Modos explícitos y operaciones previstas

El comando histórico `prepare --confirm-create-isolated` conserva su comportamiento.
Se agregan solamente estos modos explícitos, que exigen los dos opt-ins en `0`:

- `prepare-catalogos --confirm-create-isolated`: crea una base nueva; migra hasta
  el esquema anterior; inserta una marca, un modelo, un vehículo y un repuesto
  ficticios antes de la actualización. Esos INSERT de preparación usan ADO porque
  el modelo EF actual contiene columnas que aún no existen. El repuesto se crea
  antes de la primera inicialización de integridad; no se modifica una línea base.
  Genera FULL COPY_ONLY/CHECKSUM/VERIFYONLY del esquema anterior y sus fixtures;
  inicializa DVH/DVV **una sola vez**. Captura todas las columnas originales y sus
  filas, incluidos IDs, relaciones, DVH/DVV, excluyendo sólo __EFMigrationsHistory.
  Aplica únicamente la migración objetivo; exige digest idéntico de esas columnas,
  IDs exactos de migraciones, CHECK/FK/índices activos y confiables, e integridad.
  Después ejecuta el seed ficticio habitual del harness, verifica bootstrap
  pendiente y establece las marcas habituales más `MC360_Concurrency_Purpose=CATALOGOS`.
  Crea el claim vacío; no lo consume.
- `rollback-catalogos --confirm-create-isolated`: utiliza OTRA base nueva y repite
  la preparación anterior. Sin compatibilidades ni textos manuales, ejecuta Down
  hasta la migración anterior, comprueba datos e integridad y reaplica Up.
  Prepara un repuesto y una compatibilidad ficticios y exige que Down falle con
  SQL 51000 y el mensaje específico, manteniendo todas las filas, esquema e historia.
  **Elimina exclusivamente esa relación de fixture mediante EF** (operación
  prevista para independizar los casos, registrada en `fixture-removal.json`);
  conserva el repuesto. Agrega un vehículo manual y prueba el rechazo separado.
  No borra bases ni limpia el resto de los datos. Devuelve `ROLLBACK_VALIDATED`;
  no instala marcas/claim de runner y no debe concederse acceso a MC360Runner.

Los datos iniciales usan etiqueta `TEST_MIGRATION_<GUID>`, patentes `ZZ999ZZ` y,
para rollback, `ZZ998ZZ`, exclusivas dentro de cada base nueva. El repuesto anterior
usa SKU `LEGACY-MIGRATION`. Las pruebas funcionales reutilizan los fixtures
`TEST_CONCURRENCY_<GUID aleatorio>`, cuentas example.invalid, lotes y OT independientes.
La conservación de datos anteriores se verifica antes del seed: éste puede agregar
catálogos ficticios adicionales, pero no forma parte del digest de la migración.

### Comandos de preparación propuestos (identidad preparadora)

Primero compilar y revisar los binarios, sin SQL:

```powershell
Set-Location -LiteralPath (Read-Host 'Ruta local del repositorio MecaniCar360')
$env:MC360_CONCURRENCY_EXECUTE = '0'
$env:MC360_INTEGRATION_12C1 = '0'
dotnet build tests/MecaniCar360.ConcurrencySetup/MecaniCar360.ConcurrencySetup.csproj -c CierreB -p:UseAppHost=false --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build preparador fallido' }
dotnet build tests/MecaniCar360.ConcurrencyTests/MecaniCar360.ConcurrencyTests.csproj -c CierreB -p:UseAppHost=false --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build pruebas fallido' }
```

Después de autorizar expresamente la creación, ejecutar una sola vez cada bloque,
revisando el resultado del primero antes del segundo. No usar un bucle de reintentos.

```powershell
# Preparadora; creación de la base funcional.
if ([Security.Principal.WindowsIdentity]::GetCurrent().Name -ine 'BOOK-JKTL5UI49E\cabra') { throw 'Identidad preparadora inesperada' }
$env:MC360_CONCURRENCY_RUN_ID = 'c968d4d8ac84438f8a6ce0f5db746d51'
$base = 'MecaniCar360_Concurrency_' + $env:MC360_CONCURRENCY_RUN_ID
$env:MC360_CONCURRENCY_CONNECTION = "Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=$base;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False"
$env:MC360_CONCURRENCY_EXECUTE = '0'
$env:MC360_INTEGRATION_12C1 = '0'
dotnet tests/MecaniCar360.ConcurrencySetup/bin/CierreB/net8.0/MecaniCar360.ConcurrencySetup.dll prepare-catalogos --confirm-create-isolated
$codigoPreparacion = $LASTEXITCODE
if ($codigoPreparacion -ne 0) { throw "Preparación fallida ($codigoPreparacion). No repetir." }
# Exigir PREPARED, evidencia upgrade PASS, 23 IDs de migración y claim 0.
```

```powershell
# Preparadora; base separada para reversión, NO usar el GUID funcional.
if ([Security.Principal.WindowsIdentity]::GetCurrent().Name -ine 'BOOK-JKTL5UI49E\cabra') { throw 'Identidad preparadora inesperada' }
$env:MC360_CONCURRENCY_RUN_ID = 'f496d76a68ba42c3ba6c37c285cb7265'
$base = 'MecaniCar360_Concurrency_' + $env:MC360_CONCURRENCY_RUN_ID
$env:MC360_CONCURRENCY_CONNECTION = "Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=$base;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False"
$env:MC360_CONCURRENCY_EXECUTE = '0'
$env:MC360_INTEGRATION_12C1 = '0'
dotnet tests/MecaniCar360.ConcurrencySetup/bin/CierreB/net8.0/MecaniCar360.ConcurrencySetup.dll rollback-catalogos --confirm-create-isolated
$codigoRollback = $LASTEXITCODE
if ($codigoRollback -ne 0) { throw "Validación de reversión fallida ($codigoRollback). No repetir." }
# Exigir ROLLBACK_VALIDATED y los tres registros rollback-*.json PASS.
```

### Permisos y despliegue, posteriores a la preparación y con autorización

Login Windows existente; usuario únicamente en la base funcional. Permisos:
`CONNECT`, `VIEW DEFINITION`, `SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo`.
Sin roles administrativos, ALTER/CONTROL/CREATE TABLE/BACKUP ni grants de servidor.
No conceder permisos en la base de rollback ni en MecaniCar360. Revisar herencia y
verificar desde MC360Runner el servidor/base, ausencia de privilegios y
HAS_DBACCESS('MecaniCar360')=0. El guard no reemplaza esa revisión efectiva.

Desplegar el contenido completo de
`tests/MecaniCar360.ConcurrencyTests/bin/CierreB/net8.0` en
`C:\ProgramData\MecaniCar360-Pruebas\c968d4d8ac84438f8a6ce0f5db746d51\bin`.
No se desplegó ni se cambiaron ACL en esta intervención. Antes de autorizar ejecución,
comparar rutas relativas, tamaños y SHA-256; MC360Runner debe tener lectura/ejecución
en bin y escritura sólo en resultados y su TEMP. Conservar inventario de fuentes,
HEAD y estado Git: los cambios locales forman parte del paquete, no sólo HEAD.

### Escenarios preparados, todos pendientes SQL

Filtro exclusivo `Category=SqlConcurrency&Security=CATALOGOS`: **24 variantes**.

| Método (prefijo Catalogos_) | Casos | Aserciones principales |
|---|---:|---|
| VehiculoTresCombinaciones | 3 | Servicio real, persistencia independiente, sin altas de catálogo |
| CheckRechazaSQL | 6 | Se omite validación MVC deliberadamente; SQL 547 y CHECK exacto; snapshot sin cambios |
| CompatibilidadRestriccionesSQL | 3 | PK duplicada 2627; FK de repuesto/modelo 547; snapshot sin cambios |
| CompatibilidadConcurrente | 2 | Alta/alta y baja/baja; ambos resultados válidos, una mutación y una auditoría |
| CompatibilidadAuditoriaRollback | 2 | Alta/baja, fallo inyectado precommit, DML observado, rollback de filas y auditoría |
| CompatibilidadExigeAdminEfectivo | 4 | MECANICO, CLIENTE, STOCK y ADMIN inactivo rechazados; compatibilidad y mantenimiento de catálogos sin cambios |
| VehiculoAnteriorConservado | 1 | Vehículo anterior e IDs relacionados, marca/modelo y valores conservados |
| SeleccionInformativaExacta | 1 | Modelo exacto, otro modelo y manual sin resultados; consulta técnica autorizada |
| PresupuestoManualMixtoStockFactura | 2 | Agregado sin stock; envío/decisión cliente; consumo FIFO sólo con repuesto; reparación y factura desde versión aprobada, no desde precio actual |

Todos verifican DVH/DVV y FK desde SQL. Los casos invalidantes exigen el error
específico; timeouts/deadlocks/errores de conexión no son PASS. La comparación
funcional usa contextos independientes. La marca de propósito se verifica antes
del claim, sin cambiar los guards previos ni el comportamiento de campañas antiguas.
Las carreras conservan B1: llamadas coordinadas no prueban observación directa
de espera SQL. No se afirma cobertura universal de carga/deadlocks.

### Comando funcional propuesto (MC360Runner, sólo tras autorización y preflight)

Una invocación VSTest, sin /Parallel, sin reintentos. Rutas futuras de despliegue:

```powershell
$ErrorActionPreference = 'Stop'
$env:MC360_CONCURRENCY_EXECUTE = '0'
$env:MC360_INTEGRATION_12C1 = '0'
if ([Security.Principal.WindowsIdentity]::GetCurrent().Name -ine 'BOOK-JKTL5UI49E\MC360Runner') { throw 'Ejecutor incorrecto' }
$env:MC360_CONCURRENCY_RUN_ID = 'c968d4d8ac84438f8a6ce0f5db746d51'
$env:MC360_CONCURRENCY_CONNECTION = 'Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=MecaniCar360_Concurrency_c968d4d8ac84438f8a6ce0f5db746d51;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False'
$raiz = 'C:\ProgramData\MecaniCar360-Pruebas\c968d4d8ac84438f8a6ce0f5db746d51'
$dll = Join-Path $raiz 'bin\MecaniCar360.ConcurrencyTests.dll'
$resultados = Join-Path $raiz 'resultados'
$trx = 'CATALOGOS-c968d4d8ac84438f8a6ce0f5db746d51.trx'
if (!(Test-Path -LiteralPath $dll -PathType Leaf) -or !(Test-Path -LiteralPath $resultados -PathType Container)) { throw 'Despliegue incompleto' }
if (Test-Path -LiteralPath (Join-Path $resultados $trx)) { throw 'TRX existente; no sobrescribir ni repetir' }
$codigo = $null
try {
    $env:MC360_CONCURRENCY_EXECUTE = '1'
    dotnet vstest $dll '/TestCaseFilter:Category=SqlConcurrency&Security=CATALOGOS' "/ResultsDirectory:$resultados" "/Logger:trx;LogFileName=$trx"
    $codigo = $LASTEXITCODE
} finally {
    $env:MC360_CONCURRENCY_EXECUTE = '0'
    Write-Host "Código original VSTest: $codigo; no repetir esta campaña."
}
# Conservar código aunque falle la escritura posterior de evidencias.
if ($null -eq $codigo) { throw 'No se obtuvo código VSTest; inspeccionar antes de cualquier otra acción' }
try {
    $estado = Join-Path $resultados 'estado-catalogos.json'
    $archivo = [IO.File]::Open($estado,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes((@{ CodigoVSTest=$codigo; RunId=$env:MC360_CONCURRENCY_RUN_ID; Execute=$env:MC360_CONCURRENCY_EXECUTE } | ConvertTo-Json))
        $archivo.Write($bytes,0,$bytes.Length)
    } finally { $archivo.Dispose() }
} catch { Write-Warning "Error conservando estado; código VSTest original: $codigo. Conservar salida de consola." }
if ($codigo -ne 0) { throw "Campaña fallida ($codigo); no repetir" }
```

### Evidencias y límites

Preparador: conservar salida/código, ruta del backup, y
`%TEMP%\<base>\migration-evidence\` (archivos CreateNew, no reemplazados).
Los snapshots de datos sólo se procesan en memoria, sin volcar filas o secretos.
Runner: conservar TRX, estado, inventario/hashes, `%TEMP%\<base>\manifests`,
incidentes de integridad y cualquier marca ABORTED. Copiar a la carpeta permanente
privada con comparación de tamaños/SHA-256 sin eliminar originales. Preservar
ambas bases y sus backups. No se incluye limpieza automática ni restauración.

La prueba de rollback elimina únicamente una relación ficticia de la base independiente
para aislar el siguiente caso; está explicitada arriba y requiere autorización junto
con esa fase. Una excepción no esperada detiene el preparador y deja los restos para
inspección. No ejecutar reparaciones ni recalcular baseline. El backup inicial es
anterior a la migración y a la inicialización DVH/DVV; no presentarlo como respaldo
final de la campaña. Navegador y aceptación funcional siguen separados.

Validación SIN SQL de esta preparación: builds de ambos proyectos con 0 errores y
0 advertencias; 714 pruebas del proyecto principal y 31 pruebas puras del harness
(15 de metadatos/aislamiento y 16 SnapshotJson), todas aprobadas, sin omitidas.
Los 24 escenarios SQL y los modos de migración/reversión están **NO EJECUTADOS**.

## Autorregistro (13 casos SQL, ejecutados 14/12/2026)

`AutorregistroSqlTests` usa `AutorregistroSqlEnvironment` (variables `MC360_AUTOREG_EXECUTE=1` y `MC360_AUTOREG_CONNECTION`). Sólo acepta la instancia local y bases `MecaniCar360_Concurrency_<GUID>` preparadas con `ConcurrencySetup`; cada caso termina verificando DVH/DVV y claves foráneas. Corre con la identidad del preparador (no con la identidad restringida del arnés de concurrencia). Resultado: 13/13 PASS. La base se comparte entre casos: las aserciones son por Persona.
