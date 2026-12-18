# MecaniCar360 1.0 — operación local y aceptación

> Alcance vigente — 11/12/2026: Google OAuth retirado definitivamente. Se conservan autorregistro por correo, invitaciones de CAJA, activación y recuperación/cambio de contraseña locales. Seguridad: `/SeguridadCliente/Cuenta`. La migración `RetirarIdentidadesExternasGoogle` elimina únicamente la tabla de identidades externas; aplicada y verificada en la base local de desarrollo durante esta limpieza (28 migraciones y 15 conjuntos DVV válidos). Esto no acredita su aplicación en otras instalaciones. Las referencias OAuth históricas no son funcionalidades ni pruebas pendientes actuales. Las migraciones históricas permanecen intactas.


Revisión vigente: 25/11/2026 sobre `c10d0ee`. Los resultados fechados de octubre se conservan como antecedentes, no como estado del entorno actual. Guía preparada por inspección y pruebas no SQL; no acredita una instalación nueva, restore ni aceptación manual ejecutados.

## Preparación y configuración

Requiere SDK capaz de compilar .NET 8, runtime ASP.NET Core 8 y SQL Server accesible. Versiones de paquetes: `MecaniCar360.csproj` y proyecto de tests. Usar configuración externa existente; no copiar secretos a Git. La configuración estándar combina appsettings, archivo de entorno, User Secrets en Development, variables de entorno y argumentos (estos últimos prevalecen).

| Clave | Uso / precaución |
|---|---|
| `ConnectionStrings:DefaultConnection` | Confirmar servidor/base efectivos antes de arrancar; no imprimir la cadena. Destino elegido y autorizado por cada instalación; sobrescribir externamente la referencia local incluida en appsettings antes de ejecutar |
| `Arranque:ModoAceptacion` | `true` evita migraciones/seed/bootstrap/catálogo; por defecto false. No impide escrituras de negocio |
| `BootstrapAdmin:Email` | Destinatario explícito de la activación inicial ADMIN; no se deduce de Smtp:User ni modifica cuentas existentes |
| `BootstrapAdmin:OperadorSid` | SID Windows del operador autorizado para emitir/reemitir localmente; además requiere consola elevada |
| `Smtp:Host`, `Port`, `User`, `Password`, `EnableSsl` | EmailService usa User como remitente y autenticación; TLS por defecto true. No enviar correo real sin autorización |
| `Invitaciones:UrlBase` | Origen público del enlace; para el perfil HTTPS local, https://localhost:7175. No cambiar puerto sin revisar coherencia del enlace |
| `Autorregistro:RecordatorioHoras`, `VencimientoHoras`, `IntervaloMinutos`, `ReenvioMinimoMinutos` | Autorregistro público: recordatorio único (24 h), vencimiento definitivo y limpieza (48 h), período del worker (5 min) y espera mínima entre reenvíos (5 min). Se valida su coherencia al iniciar (vencimiento > recordatorio, ≤ 30 días) |
| `Evidencias:Directorio` | Por defecto App_Data/Evidencias, privado, fuera de wwwroot; preservar archivos junto a la base |
| `Integridad:DirectorioIncidentes` | Por defecto App_Data/Integridad; registro privado de incidentes, puede escribir archivos incluso en aceptación |

Conservar los datos existentes y registrar cuáles quedan protegidos en cada instalación. `TEST_CIERRE10_A123` es una referencia histórica; no se consultó su existencia actual. No crear cuentas, cambiar permisos ni consumir enlaces sólo para conseguir un PASS.

## Arranque de aceptación sobre base existente

No ejecutar si el destino no coincide, falta la base/esquema o se necesita inicializar integridad. Esas operaciones requieren autorización específica. Comprobar puerto y procesos existentes; no terminar procesos ajenos.

Desde la raíz, compilar sin iniciar el host; elegir otra configuración si su binario está en uso:

```powershell
dotnet build MecaniCar360.csproj --configuration CierreB -p:UseAppHost=false -v:q
dotnet bin/CierreB/net8.0/MecaniCar360.dll --environment=Development --urls=https://localhost:7175 --Arranque:ModoAceptacion=true
```

El segundo comando **abre SQL para verificar integridad** y debe ejecutarse sólo en una sesión de arranque autorizada. Mantener esa terminal abierta; Ctrl+C detiene únicamente ese host. No usar el arranque normal como sustituto: llama a Database.Migrate e InicializadorBD. No cambiar configuración persistente para activar aceptación.

Comprobación de lectura, sin login ni cookies existentes:

```powershell
(Invoke-WebRequest https://localhost:7175/Account/Login -UseBasicParsing).StatusCode
```

Esperado: 200 y formulario Login. El middleware permite continuar sólo con integridad válida. Un 503 significa detener aceptación e investigar incidente privado; no recalcular baseline, ejecutar seed ni editar verificadores. Un 200 no prueba las cuentas ni la integridad después de futuras escrituras. El 14/10 se obtuvo 200 en una sesión anterior; esta guía no certifica que el proceso siga activo hoy.

## Pruebas seguras y diagnóstico

### Retiro definitivo de Google y migración 28

Identificador: `20261211235813_RetirarIdentidadesExternasGoogle`. Script para revisión: [SQL de la migración](../scripts/20261211235813_RetirarIdentidadesExternasGoogle.sql).

No configurar proveedor, callback ni cookie externa. Los endpoints anteriores devuelven 404.
El modelo conserva Persona, Usuario, invitaciones y enlaces de contraseña locales.
La nueva migración elimina únicamente `IdentidadesExternas`; no cambia los 15 conjuntos DVH/DVV.

**Estado histórico (11/12/2026), aplicada y verificada en la base local autorizada: 28 migraciones y 15 conjuntos DVV válidos.** El repositorio contiene hoy 35 migraciones y 20 conjuntos DVV. Antes de actualizar otra instalación o recrear una base, comprobar instancia,
nombre, entorno y respaldo; solicitar confirmación explícita. No iniciar la aplicación para
aplicar implícitamente la migración. No tocar bases E2E, Concurrency, compartidas o producción.
Antes de migrar, verificar que cada cuenta vinculada tenga una credencial BCrypt local y una
invitación consumida de la misma persona para su correo de acceso actual. Una cuenta creada
con Google puede haber agregado contraseña sin pasar por esa invitación. En ese caso perdería
el acceso al portal y a la recuperación de contraseña.

La migración y el script detienen el borrado con el error 51001 si falta alguno
de esos requisitos. Conservar los vínculos y resolver la verificación de titularidad con el
responsable de la instalación antes de reintentar. No fabricar invitaciones consumidas ni
vincular usuarios por coincidencia de correo. Si la migración 28 ya se aplicó, el control
no se ejecuta retroactivamente. Ante cuentas afectadas, revisar el respaldo previo y solicitar
autorización para la recuperación.

`Up` elimina la tabla y sus identidades. `Down` recrea la estructura vacía, no recupera
los vínculos eliminados. Recuperar datos requiere un respaldo verificado.
Se conservan las 27 migraciones anteriores (cifras de esa fecha; ver el total actual en la sección de instalación).
No recalcular DVH/DVV: la tabla retirada nunca perteneció a su cobertura.

### Menú personal

El encabezado mantiene nombre y notificaciones. **Mi cuenta** agrupa Mis datos para CLIENTE habilitado con sus permisos, seguridad y cierre de sesión. Agregar/cambiar contraseña del cliente envía el enlace mediante el POST existente; las cuentas locales que usan Account conservan su formulario con contraseña actual. Recuperar contraseña permanece en Login. No se ofrece vinculación Google. La seguridad local del cliente se consulta en `/SeguridadCliente/Cuenta`. Cerrar sesión conserva POST y antiforgery.

Comprobar con Tab, Enter, flechas y Escape el desplegable en escritorio y móvil. La revisión de marcado y los tests no sustituyen esta aceptación en navegador.

```powershell
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration CierreB -p:UseAppHost=false --filter 'FullyQualifiedName!~OnboardingSqlIntegrationTests' -v:q
git diff --check
```

No habilitar opt-in de integración ni ejecutar todos los proyectos indiscriminadamente. Resultado vigente (15/12/2026): build sin errores ni advertencias; 935 pruebas no SQL aprobadas, con modelo/snapshot alineados; 35 escenarios SQL aprobados en una base descartable. El arnés con identidad restringida y las integraciones con opt-in no se ejecutaron.

| Síntoma | Comprobación mínima | Qué evitar |
|---|---|---|
| Sin conexión HTTP | Proceso, puerto, entorno y log sanitizado del host autorizado | Reiniciar instancias ajenas o cambiar conexión a otra base |
| 503 de integridad | Incidente, accesibilidad SQL, esquema/baseline y versión por lectura autorizada | Reparación automática, eliminación de datos, recalcular hashes |
| Acceso denegado | Cuenta activa, patente efectiva, ownership/asignación; retornar por Account/Inicio | Ampliar permisos o bypass para ocultar el problema |
| Correo no llega | UrlBase presente, parámetros SMTP, resultado operativo sanitizado | Repetir envíos masivos, imprimir token/contraseña o asumir entrega por respuesta pública neutra |
| Google no disponible | Comportamiento esperado: proveedor retirado definitivamente; usar acceso local | Intentar habilitarlo con claves o vincular por coincidencia de correo/DNI |
| Error de negocio | Guardar mensaje y pasos con IDs ficticios; comprobar estado vigente | Reintentar escrituras a ciegas o editar SQL manualmente |

## Sesión manual por perfil

Usar la matriz de aceptación vigente (IDs AC/AD/CO/ST/CL/PV). Antes de mutar datos, autorizar un escenario separado y registrar IDs en manifiesto privado externo. Login puede registrar auditoría; no equivale a consulta sin efectos. No se han confirmado aquí cuentas disponibles por rol.

| Perfil | Secuencia concreta | Esperado |
|---|---|---|
| ADMIN | Login → Inicio/Admin → menú → Dashboard → Personas y cuentas → buscar → detalle → asignación de roles existentes → Marca/Modelo/Detalle → Auditoría/Reportes → salir | Entradas autorizadas, datos legibles, retorno funcional; CLIENTE protegido del circuito de roles y último ADMIN protegido en pruebas autorizadas |
| STOCK | Login → Repuestos → detalle/movimientos/proveedores → ingreso de existencias autorizado; comprobar rechazo del mantenimiento de fichas reservado a ADMIN | Errores visibles conservan entrada; existencia deriva de movimiento; inactivos no llevan a enlaces incompatibles |
| CAJA | Login → Clientes → cliente/vehículo → turno confirmado → recepción y generación de OT → seguimiento → factura/pago/entrega tras trabajo mecánico | Titularidad correcta, ingreso/OT únicos; no puede asignar mecánicos; no factura/entrega antes de requisitos; saldo y egreso coherentes |
| MECANICO | Login → pendientes/asignadas → tomar voluntariamente OT disponible sin asignar, o abrir OT asignada directamente por ADMIN → diagnóstico/evidencias → presupuesto/repuestos → enviar → reparar/finalizar tras aprobación | Sólo OT permitida; no tomar OT ocupada por otro mecánico; consulta técnica sin datos comerciales; mensajes claros y estados/historial coherentes |
| CLIENTE | Login → Mis datos/vehículos/turnos/órdenes → presupuesto propio → decidir → factura/garantía/calificación → seguridad de cuenta | Sólo recursos propios; acciones locales de contraseña según estado real; no acceso ajeno ni duplicación de cuenta |

Ejecutar un camino aprobado y uno rechazado sobre registros diferentes. En el rechazado comprobar motivo y factura sólo de diagnóstico (sus consumibles no se facturan ni se reintegran). Importes: pago parcial, saldo final y rechazo de sobrepago; no realizar una transacción bancaria real.

Visual: a 1366 px hacer recorrido completo; a 320/375 repetir menú y formularios representativos; a 768 tablas/menú; zoom 200 %, Tab/Shift+Tab/Enter/Espacio y foco visible. Esperado: acciones alcanzables, etiquetas persistentes, mensajes legibles, scroll limitado a tablas, sin errores JS/CSP que impidan operar. No guardar capturas con secretos ni URL de token completa. Registrar cada caso PASS/FAIL/NO EJECUTADO con fecha, versión, perfil e IDs, no sólo “se ve bien”.

## Concurrencia aislada: autorización pendiente

Seguir exclusivamente [README del harness](../tests/MecaniCar360.ConcurrencyTests/README.md), que contiene comandos exactos de preparación/ejecución. **No ejecutarlos como parte de esta guía cotidiana.**

Lista de autorización previa:

1. Base nueva exacta `MecaniCar360_Concurrency_<GUID_N>` en instancia autorizada; nunca MecaniCar360. GUID nuevo para preparación y el mismo para runner.
2. Dos identidades Windows: preparador con creación/migraciones/backup; runner distinto con CONNECT, DML y VIEW DEFINITION sólo de la base aislada, sin acceso a desarrollo ni privilegios administrativos.
3. Conexión exclusiva `MC360_CONCURRENCY_CONNECTION`; sin appsettings/User Secrets/DefaultConnection. `MC360_CONCURRENCY_RUN_ID` y opt-in `MC360_CONCURRENCY_EXECUTE` según README.
4. Preparación escribe base/esquema/baseline/fixtures y backup: autorización explícita separada. Si falla, detenerse, no borrar ni reparar automáticamente. Directorio de backup accesible al servicio SQL y espacio disponible.
5. Runner no crea/migra/restaura bases; claim único impide reutilización. No paralelismo entre escenarios, ni retries para ocultar fallos. Conservar manifiestos/resultados sin secretos.
6. Esperar la cantidad exacta del filtro autorizado y verificar DVH/DVV/FK mediante contexto independiente; no ejecutar todos los escenarios indiscriminadamente. Timeout, deadlock o aborto no son PASS; si quedan tareas activas, base no reutilizable y revisión autorizada.
7. B1 sigue abierto: barreras coordinan ejecuciones, no observan espera efectiva SQL. No agregar DMV, procedimientos firmados ni permisos de servidor para cerrarlo.

No se ejecutó preparación, backup, migraciones ni ninguno de esos casos en esta sesión. La limpieza posterior también necesita autorización.

## Instalación nueva, backup y recuperación

Una instalación nueva es una operación de base autorizada aparte: confirmar destino y versión → aplicar migraciones existentes → backup verificado y baseline según [integridad](integridad-dvh-dvv.md) → bootstrap normal → verificación. No usar este procedimiento para reinicializar desarrollo. `--sin-escrituras` confirma ventana exclusiva, no dry run.

Seguir [backup-restore.md](backup-restore.md) para scripts y permisos. Custodiar por separado SQL, evidencias físicas, código/versiones, configuración externa, claves Data Protection y certificados. SQL solo no recupera los archivos. Ante incidente conservar logs sanitizados y backups; no restaurar encima de MecaniCar360 sin autorización. Validar una recuperación en destino aislado cuando se autorice; no se declara ensayada por leer la guía.

### Activación inicial ADMIN por correo (implementación 04/11/2026)

Sólo una instalación nueva crea `admin` sin contraseña, inactivo y con `PrimerLogin=true`.
Persona, usuario, rol y marca de activación se confirman conjuntamente. Una cuenta ADMIN
existente, incluso suspendida, no se reemplaza ni se habilita: el bootstrap no es recuperación
administrativa. `BootstrapAdmin:Password` dejó de utilizarse; no se generan contraseñas temporales.

Antes del bootstrap autorizado configurar externamente `BootstrapAdmin:Email`,
`BootstrapAdmin:OperadorSid`, SMTP e `Invitaciones:UrlBase` (HTTPS, sin query, fragmento ni
credenciales). El destinatario puede coincidir con `Smtp:User`, pero ambos son independientes.
Ejemplo de configuración **manual, no ejecutada por esta implementación**, desde la raíz:

```powershell
whoami /user
dotnet user-secrets set 'BootstrapAdmin:Email' '<correo administrativo real>' --project MecaniCar360.csproj
dotnet user-secrets set 'BootstrapAdmin:OperadorSid' '<SID del operador Windows>' --project MecaniCar360.csproj
```

La consola de emisión debe ejecutarse como ese mismo usuario Windows, **elevada**.
No es un rol nuevo de la aplicación ni una cuenta secreta. El permiso protege contra
una invocación web o un operador Windows distinto; quien controla la configuración,
el código o SQL con privilegios ya pertenece a la frontera técnica de confianza.
No cambiar ACL ni conceder permisos SQL automáticamente para hacerlo funcionar.

El seed no envía correos y los reinicios normales no reemplazan enlaces. Después de
crear la instalación mediante el procedimiento anterior y comprobar su integridad,
iniciar el host HTTPS con `--Arranque:ModoAceptacion=true`. Para **enviar el primer enlace**
o **reemitir uno vencido/fallido**, usar otra consola elevada y confirmar el destino real:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development' # permite leer User Secrets del mismo operador
dotnet run --no-build --project MecaniCar360.csproj --configuration CierreB --no-launch-profile -- --bootstrap-admin-enviar --confirmar-servidor '<instancia exacta>' --confirmar-base '<base exacta>'
```

Este comando requiere autorización operativa para escribir la fila técnica/auditoría y
enviar SMTP. **No ejecutarlo contra la base actual para probarlo.** Sólo usa autenticación
SQL integrada, comprueba instancia/base reales e integridad antes de emitir; no inicia el
servidor web, no migra, no hace seed ni inicializa DVH/DVV. No imprime destinatario, token,
enlace, contraseña ni cadena. Retorna 0 si SMTP aceptó el mensaje e integridad sigue válida;
1 ante rechazo/fallo y 2 ante argumentos inválidos. No hay reintentos automáticos.

Abrir el correo en el equipo de la instalación (`localhost` se refiere al equipo donde se
abre el navegador), preferentemente sin otra sesión web. La URL contiene el token en el
fragmento, que el script elimina de la barra y entrega por header. No guardar HAR, headers,
cuerpos de petición, enlaces o correos en logs/evidencias. No habilitar logging HTTP sensible.
El formulario exige antiforgery, contraseña/confirmación y teléfono opcional con las reglas
de primer ingreso. Se valida el máximo de 72 bytes UTF-8 sin truncar. Al confirmar se activan
la cuenta y su credencial, se completa PrimerLogin, rota SecurityStamp y consume el enlace
en una misma transacción con auditoría y mantenimiento DVH/DVV. No inicia sesión: acceder
después al login normal como `admin` con la contraseña elegida.

El enlace dura 10 minutos. Lectura o contraseña inválida no lo consumen. Sólo puede
reemitarse desde el comando local para la marca pendiente original, con el mismo correo
configurado; nunca para un ADMIN legado o activado. Los reenvíos comparten una espera
persistente de 60 segundos y reemplazan el enlace anterior. No existe solicitud pública.
Si SMTP falla, se intenta invalidar únicamente el token afectado; si falla también esa
escritura, conserva su vencimiento. SMTP se ejecuta fuera de la transacción: su aceptación
no prueba entrega. Si el proceso termina después del commit y antes/durante SMTP, esperar
el intervalo y reemitir localmente. Si la activación se confirmó pero se perdió la respuesta,
usar login; no repetir bootstrap. Cambiar el destinatario en configuración no transfiere
la cuenta: requeriría revisión explícita, no hay mecanismo web para hacerlo.

Se reutiliza `EnlacesPasswordCliente`, `Finalidad=Agregar` y sus columnas existentes, con
hashes separados por propósito `MecaniCar360.BootstrapAdmin.Activacion.v1` para token,
stamp y correo. La marca inicial está invalidada y no contiene un token utilizable.
No se amplía el flujo CLIENTE ni sus permisos. No se agrega migración: la tabla técnica
continúa fuera de DVH/DVV; las entidades protegidas conservan la cobertura vigente.
Un atacante con escritura directa en SQL/configuración no queda contenido por este mecanismo.

Los 11 escenarios SQL ADMINACT están aprobados; ver el [cierre del harness](../tests/MecaniCar360.ConcurrencyTests/README.md#cierre-adminact-20261110). Pendientes: emisión/reemisión local privilegiada, rollback del bootstrap inicial, preservación de administradores por el seed, SMTP real, navegador y login administrativo posterior. No usar este procedimiento
como permiso para borrar o reinicializar la base de la defensa.

## Recepción con cupos diarios y ausencias automáticas

La versión de turnos requiere la migración `20261116192945_ConfigurarCuposRecepcion`
(posición 22 de las 35 migraciones actuales). Su presencia en código no demuestra aplicación en una instalación. Antes de iniciar esta versión,
respaldar y verificar la base, revisar el script y autorizar por separado su aplicación.
No ejecutar seeds ni recalcular la línea base DVH/DVV para incorporar esta configuración.
La migración crea dos tablas, su configuración inicial y un índice de Turnos; no actualiza
ni elimina reservas históricas. La configuración queda fuera del registro actual DVH/DVV;
sus cambios administrativos generan auditorías protegidas por el coordinador existente.

ADMIN efectivo accede a **Cupos de recepción**. Valor inicial: 24 recepciones por día
(horario corrido 08–18; reservas 08:30–16:45 cada 45 minutos, dos vehículos por horario), tolerancia
30 minutos y zona `Argentina Standard Time`. Los límites horarios existentes siguen
vigentes: una reserva debe satisfacer ambos límites. Las excepciones por fecha pueden
ser cero; eliminarlas restaura el valor diario predeterminado. Una reducción conserva
las reservas y advierte si exceden el nuevo cupo. Reprogramar dentro de la misma fecha
no incrementa su ocupación diaria, pero debe satisfacer el límite del horario destino.
La atención inmediata consume la franja en la que ocurre y se admite desde la primera recepción hasta el límite de recepción (cierre menos margen; 17:00 con la configuración predeterminada), aunque su hora no coincida con una franja programada; sigue sujeta a cupo diario, capacidad de la franja y demás validaciones. Además de `TURNO_CREAR`, el servidor exige la patente efectiva `INGRESO_REGISTRAR` (denegaciones individuales incluidas); la reserva propia del cliente (`CLIENTE_TURNO_CREAR`) sólo admite turnos programados y no acepta el indicador de atención inmediata.
`ConfiguracionTaller` conserva apertura/cierre y capacidad e incorpora márgenes configurables
`MargenDespuesAperturaMinutos=30` y `MargenAntesCierreMinutos=60`. La grilla parte de
08:30 y no supera 17:00, por lo que su última recepción es 16:45. No hay pausa al mediodía.
La configuración externa puede sobrescribir estos valores: revisarla antes de la aceptación.
Los cupos visibles son el mínimo entre el remanente horario y el diario; se revalidan al
guardar bajo la transacción existente. Las reservas históricas fuera de la grilla se
conservan y se muestran; no se trasladan automáticamente a un horario nuevo.

Las altas quedan Confirmadas. Pendiente, Confirmado y Finalizado consumen cupo;
Cancelado y ClienteAusente no. Finalizado se presenta como Recepcionado: no implica
reparación terminada. Se conserva la confirmación de pendientes históricos.

El proceso de ausencias corre cada minuto mientras la aplicación está funcionando y la
integridad es válida. También se revalida al consultar agenda/turnos, reservar,
reprogramar y recepcionar. **Estas consultas pueden persistir ausencias vencidas**, incluso
de turnos históricos. La actualización revalida bajo transacción, registra historial y
auditoría y no afecta ingresos ya registrados. Reducir la tolerancia afecta a reservas
existentes. Revisar las fechas antes de habilitar esta versión en la base de aceptación.
No cambiar el reloj para probarla: utilizar datos nuevos y horarios controlados.

El servidor debe mantener el reloj sincronizado y el desplazamiento de la zona de la
agenda; una discrepancia detiene el procesamiento en lugar de marcar ausencias con otra
hora. El proceso periódico omite trabajo con migraciones pendientes; esto no reemplaza
la aplicación previa de la migración para utilizar los formularios nuevos. Un salto
incorrecto del reloj del sistema sigue siendo un riesgo operativo.

Los indicadores ADMIN separan trabajo técnico pendiente, reparación finalizada,
rechazados pendientes y presencia física. No restringen reservas futuras. Una reparación
finalizada no habilita por sí sola la entrega: se conservan factura, pago y demás controles.

Aceptación pendiente (sin reutilizar datos protegidos): configurar excepción de un cupo,
reservar como CLIENTE y comprobar Confirmado; intentar otra reserva; cancelar y volver a
reservar; bloquear una fecha y eliminar su excepción; reducir por debajo de la ocupación
sin perder reservas; recepcionar dentro de tolerancia como CAJA sin asignar mecánico;
comprobar ausencia vencida única, historial y auditoría; completar reparación/pago/entrega.
Verificar rechazo de GET/POST de configuración para CAJA y CLIENTE. La revisión de cupos
no sustituye la aceptación completa del circuito ni las pruebas SQL de concurrencia.


## Instalación desde cero — secuencia explícita, no ejecutada en esta revisión

Aplicar sólo a una instalación nueva autorizada; no reutilizar bases E2E, Concurrency ni una base con datos ajenos. No hay borrado automático. Desde la raíz del repositorio:

1. Instalar SDK .NET 8 y SQL Server accesible. Restaurar con `dotnet restore MecaniCar360.csproj` y compilar CierreB. Requisitos: SDK .NET 8 (`net8.0`; no hay `global.json`), EF Core 8.0.2 y SQL Server. `CierreB` no está declarada en `MecaniCar360.sln` (sólo Debug/Release): compilar siempre el `.csproj` (`dotnet build MecaniCar360.csproj --configuration CierreB -p:UseAppHost=false`); `dotnet build MecaniCar360.sln -c CierreB` produce el aviso MSB4126 (configuración de solución inexistente). Para herramientas EF usar `dotnet ef --version`; si falta, instalar explícitamente una versión compatible, por ejemplo `dotnet tool install --global dotnet-ef --version 8.0.2`. No actualizar herramientas existentes a ciegas.
2. Configurar externamente `ConnectionStrings:DefaultConnection` con la instancia y base nuevas autorizadas. Usar User Secrets en Development o `ConnectionStrings__DefaultConnection` temporal. La configuración versionada contiene una referencia de equipo local que **no debe usarse como destino predeterminado por un colaborador**. Nunca pegar conexiones privadas ni claves SMTP en documentación, commits o capturas. Configurar el destinatario ADMIN y SID reales según la sección de activación; consultar `whoami /user`. No existe contraseña ADMIN inicial.
3. Verificar el certificado: `dotnet dev-certs https --check --trust`. Si no está disponible/confiado, su instalación o confianza requiere intervención local explícita (`dotnet dev-certs https --trust`). No omitir validaciones HTTPS para resolverlo. Puerto 7175 libre; `localhost` sólo sirve en ese equipo.
4. Con la aplicación detenida, confirmar instancia/base con el operador SQL y que el destino nuevo no contiene datos. Fijar `$env:ASPNETCORE_ENVIRONMENT = 'Development'` si se usan User Secrets. `Data/MecaniCarContextDesignFactory.cs` carga configuración sin iniciar MVC/seed. Revisar y aplicar sólo el objetivo actual:

```powershell
dotnet ef migrations script 0 20261216054617_CambioEmailClienteAutoservicio --project MecaniCar360.csproj --startup-project MecaniCar360.csproj --configuration CierreB --output "$env:TEMP/MC360-instalacion-revision.sql"
# Después de revisar el script, confirmar destino y autorizar la escritura:
dotnet ef database update 20261216054617_CambioEmailClienteAutoservicio --project MecaniCar360.csproj --startup-project MecaniCar360.csproj --configuration CierreB
```

No reutilizar/sobrescribir un script de revisión anterior: elegir otra ruta si ya existe. Las migraciones son 35 (incrementales, desde `InitialCreate`) y la última es `20261216054617_CambioEmailClienteAutoservicio`; el objetivo del comando debe coincidir con ella (`ls Migrations`). No generar una nueva ni eliminar las históricas. El comando EF escribe exclusivamente en el destino de la configuración efectiva, por lo que la comprobación del paso 4 es obligatoria.

5. Antes del primer seed: ejecutar `scripts/backup.ps1` con `-ConnectionString` SecureString y `-ServerBackupDirectory` del servidor, siguiendo [backup-restore.md](backup-restore.md). El script usa COPY_ONLY/CHECKSUM y VERIFYONLY; conservar ruta, tamaño, SHA-256 y copia adicional verificada. No incluir el `.bak` en Git.
6. Inicializar una única línea base sobre el esquema nuevo completo (las 35 migraciones; cubre las 20 tablas protegidas, incluida `PersonaPatentes`). No usar `transicionar*` en una instalación nueva: esas transiciones son sólo para bases existentes (orden: `transicionar`, `transicionar-auditoria`, `transicionar-permisos`, `transicionar-excepciones`, luego `verificar`). La inicialización requiere backup ya verificado y ventana exclusiva. Estos comandos son operaciones autorizables, **no diagnósticos sin escritura**:

```powershell
dotnet run --project tools/Integridad/Integridad.csproj -- inicializar --proyecto . --backup '<ruta del backup accesible para SQL Server>' --confirmar-linea-base --sin-escrituras
dotnet run --project tools/Integridad/Integridad.csproj -- verificar --proyecto .
```

Exigir código 0 e integridad válida. Si hay baseline previa/parcial o error, detenerse; no recalcular ni reparar automáticamente.

7. Con todas las migraciones aplicadas y la integridad válida, iniciar una vez el bootstrap normal autorizado: `dotnet run --no-build --project MecaniCar360.csproj --configuration CierreB --launch-profile https -- --Arranque:ModoAceptacion=false`. Este arranque puede migrar y crear seguridad, ADMIN pendiente y catálogo inicial; **no es sólo lectura**. Confirmar esquema objetivo antes de invocarlo. Verificar integridad posterior y ADMIN pendiente, luego detener este host con Ctrl+C y volver al arranque de aceptación. No hay garantía de atomicidad de todo el seed como una única operación; ante fallo conservar estado y diagnosticar.
8. Emitir el enlace ADMIN desde la consola elevada autorizada mediante el comando documentado arriba; activa SMTP real sólo con autorización. Completar navegador y login sin registrar token/contraseña. Después crear cuentas y datos por formularios normales, con autorización por escenario.

El arranque normal (paso 7) ejecuta `Database.Migrate()` en `InicializadorBD` salvo `Arranque:ModoAceptacion=true`, por lo que migrar antes con EF y preparar la línea base es lo que evita que el seed corra sin ella. La instalación desde cero con las 35 migraciones sobre una base descartable se probó en las revisiones SEGURIDAD-13/14 (informes externos, no incluidos en el repositorio); esta guía y su secuencia exacta **no se ejecutaron en esta revisión documental (NO EJECUTADO)**. No se probó una instalación nueva de un colaborador. Tampoco se verificaron servidor, certificado, permisos, respaldo ni estado de una base. Para actualizar una instalación existente: backup previo de datos y evidencias, script entre migraciones efectivamente aplicadas y objetivo, revisión de compatibilidad y ejecución autorizada; no seguir la inicialización de baseline de una instalación nueva.

### Actualización del catálogo de seguridad y modo aceptación

`Arranque:ModoAceptacion=true` omite migraciones, seed y bootstrap: una base sembrada con una versión anterior conserva su catálogo (por ejemplo, sin `ORDEN_CERRAR`) aunque el binario sea nuevo. No es un defecto del control de acceso (falla cerrado): para aplicar la actualización hay que iniciar **una vez** sin ese modo, con instancia/base confirmadas y respaldo previo. Desde la rama `refactor/optimizacion-seguridad` el arranque registra advertencias de sólo lectura (`CatalogoSeguridad`) si faltan patentes obligatorias o quedan patentes/familias obsoletas. En bases existentes con DVH/DVV, completar antes del arranque el [procedimiento de actualización](#permisos-individuales--procedimiento-de-actualización-de-una-base-existente).


## Pruebas SQL en bases descartables (rama `refactor/optimizacion-seguridad`)

Todas las pruebas SQL opt-in aceptan **únicamente** bases `MecaniCar360_Concurrency_<GUID N>` en `BOOK-JKTL5UI49E\CABRALPEDRO` con autenticación integrada; rechazan explícitamente `MecaniCar360` y `MecaniCar360_Documentacion`. Cada base se crea con `tests/MecaniCar360.ConcurrencySetup ... prepare --confirm-create-isolated` (ver su README) y no se elimina automáticamente.

| Variable | Pruebas que habilita |
|---|---|
| `MC360_SEG_CONNECTION` | Hechos SQL de `SeguridadCatalogoSqlTests` (catálogo, permisos, roles, auditoría, SMTP/compensaciones, concurrencia y superposición) |
| `MC360_INTEGRATION_12C1=1` + `MC360_TEST_CONNECTION` | `OnboardingSqlIntegrationTests` (levanta la app compilada en `bin/<config>` contra la base y un SMTP local en memoria) |
| `MC360_CIRCUITO=1` + `MC360_CIRCUITO_CONNECTION` | `FacturacionCircuitoSqlIntegrationTests` (circuito presupuesto → factura → pago → entrega → garantía) |
| `MC360_CIRCUITO_CONSERVAR=1` | Conserva los datos ficticios del circuito para inspección en el navegador (en lugar de limpiarlos) |
| `MC360_UI_PASSWORD` (+ `MC360_SEG_CONNECTION`) | `Recorrido_SemillaDeUsuarios`: siembra `ui_admin`, `ui_caja`, `ui_mecanico`, `ui_stock` y `ui_cliente` (con correo verificado) para recorridos manuales |

- **Base limpia vs. conservación.** El circuito usa identificadores fijos (p. ej. la patente `CIRCOB1`): tras una ejecución con `MC360_CIRCUITO_CONSERVAR=1` **no** debe repetirse sobre esa misma base (falla por duplicados, no por un defecto). Para repetir, usar una base nueva; sin la opción, el circuito limpia sus datos y es repetible.
- **Precondiciones.** El circuito necesita un ADMIN activo (la base recién preparada sólo tiene el bootstrap pendiente): sembrar primero con `Recorrido_SemillaDeUsuarios`. Onboarding no requiere datos previos.
- **Arnés de 28 escenarios** (`MecaniCar360.ConcurrencyTests`): sigue exigiendo una segunda identidad Windows restringida provisionada por el DBA; ver `SEGURIDAD-10` para requisitos, comandos y reversión.
- **Prueba histórica del 15/12/2026.** La transición del catálogo anterior a `SeguridadCatalogoIntegridad` terminaba con 19 DVV. La versión actual exige también la transición de excepciones antes de arrancar.

### PDF y entornos sin fuente Arial (WSL/Linux)

Los PDF se generan con PDFsharp y la fuente Arial de Windows (`GlobalFontSettings.UseWindowsFontsUnderWindows`); el despliegue vigente es Windows. En WSL/Linux sin Arial fallan las pruebas que generan PDF (por ejemplo `ReportesArchivosTests`): es una limitación de entorno, no un defecto funcional: el código solicita Arial de Windows y la distribución Ubuntu de WSL de esta máquina no tiene ninguna fuente Arial (verificado) ni el SDK de .NET, por lo que la falla de esas pruebas en WSL no se reprodujo aquí; en Windows pasan. No se agregan dependencias ni se refactoriza para multiplataforma en esta rama.

### Limpieza del circuito de facturación

`FacturacionCircuitoSqlIntegrationTests` registra las marcas de todos los datos ficticios (incluido el segundo cliente de `MC360_CIRCUITO_PENDIENTES=1`) antes de crearlos y las limpia en el `finally`, también ante una aserción fallida; luego comprueba que no queden personas, cuentas ni invitaciones. `MC360_CIRCUITO_CONSERVAR=1` omite la limpieza para inspección manual en una base descartable.

## Permisos individuales — procedimiento de actualización de una base existente

Sólo sobre bases descartables hasta su validación; **no** aplicar a `MecaniCar360` ni `MecaniCar360_Documentacion` sin autorización específica.

1. Confirmar la base de destino, detener los escritores y verificar un respaldo FULL con CHECKSUM de esa base. Mantener la ventana exclusiva durante la actualización. Ver [respaldo y restauración](backup-restore.md).
2. Aplicar las migraciones pendientes hasta `PermisosIndividualesPersona`. La nueva tabla `PersonaPatentes` debe estar vacía y sin línea base.
3. Con `tools/Integridad`, completar sólo las [transiciones pendientes](integridad-dvh-dvv.md) en este orden: `transicionar`, `transicionar-auditoria`, `transicionar-permisos`, `transicionar-excepciones`. Si la base ya tiene los 19 DVV de la etapa de permisos, ejecutar únicamente la última. Cada transición requiere `--backup "<ruta del respaldo>" --confirmar-transicion --sin-escrituras`. El último indicador confirma la ventana exclusiva y la operación escribe verificadores.
4. Ejecutar `verificar` y exigir integridad válida para las 20 tablas antes de iniciar la aplicación. Si falta el DVV de `PersonaPatentes`, la verificación previa impide el seed y las peticiones reciben HTTP 503.
5. Iniciar la aplicación sin `Arranque:ModoAceptacion`. El seed divide `STOCK_MOVIMIENTO` y `STOCK_MODIFICAR`, crea `USUARIO_PERMISOS_ADMINISTRAR` y comprueba que cada rol conserve sus operaciones.
6. Volver a ejecutar `verificar` y comprobar el catálogo de 85 patentes, 36 familias, 86 asociaciones familia-patente y 22 rol-familia.
