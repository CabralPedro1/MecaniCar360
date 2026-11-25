# MecaniCar360 1.0 — operación local y aceptación

> Alcance vigente — 17/11/2026: Google está temporalmente deshabilitado (CU-008/CU-009 y las partes Google de CL01/CL05/AC04 quedan fuera de la aceptación vigente). Se mantienen registro por correo, invitaciones CAJA, activación local y recuperación/agregado/cambio de contraseña. Seguridad de mi cuenta: `/SeguridadCliente/Cuenta`. No se registra OAuth ni su cookie temporal; los endpoints Google y `/signin-google` no están disponibles, aunque existan claves externas. Las referencias y resultados Google anteriores se conservan como antecedentes, no como instrucciones actuales. No se eliminan identidades ni migraciones históricas. No configurar Google para esta aceptación.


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
| `Authentication:Google:ClientId`, `ClientSecret` | Claves históricas sin habilitación del proveedor; no configurarlas para la aceptación actual |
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

### Antecedente histórico de Google OAuth — NO ejecutar

Google está deshabilitado en `Program.cs`; `GoogleClienteController` tiene `[NonController]` y `/signin-google` no está publicado. El procedimiento siguiente describe una versión anterior, no el código vigente ni una instrucción de instalación. Se conserva por trazabilidad; no registrar clientes OAuth ni cambiar configuración para seguirlo.

`Program.cs` registra `AgregarGoogleCliente`; `Helpers/GoogleClienteConfiguracion.cs` conserva el callback del middleware `/signin-google`. El test `Google_ConfiguraSubjectVerificado_SinGuardarTokens` comprueba ese valor sin red ni SQL. `GoogleClienteController.Callback` es el destino interno posterior, no la URI que debe registrarse en Google.

| Perfil / origen utilizado en el navegador | URI de redirección autorizada |
|---|---|
| `https`, HTTPS recomendado | `https://localhost:7175/signin-google` |
| `http`, sólo si se usa ese origen local | `http://localhost:5190/signin-google` |
| IIS Express, sólo si se utiliza | `https://localhost:44310/signin-google` |

Para resolver `redirect_uri_mismatch`:

1. Abrir Google Cloud Console → Google Auth Platform → Clients (o APIs y servicios → Credenciales), en el proyecto del cliente OAuth configurado.
2. Seleccionar el cliente de tipo aplicación web cuyo ID coincide con `Authentication:Google:ClientId`, sin publicar su valor ni el secreto.
3. En **URI de redirección autorizadas**, agregar exactamente `https://localhost:7175/signin-google`. Conservar las URI existentes que se utilicen. Agregar las alternativas de la tabla sólo si se necesitan; configurar únicamente un origen JavaScript no sustituye esta URI.
4. Guardar y volver a iniciar el flujo desde `https://localhost:7175/Account/Login`. Esquema, host, puerto, ruta y barra final deben coincidir exactamente. Si persiste, comparar sólo el parámetro `redirect_uri` enviado con el registro; no compartir la URL completa de OAuth, códigos ni `state`.
5. Si el cliente está en modo de prueba y exige usuarios de prueba, verificar el usuario permitido en Audience. Es un requisito separado del error de URI.

El perfil `https` de `Properties/launchSettings.json` establece Development, que carga User Secrets. En una sesión de arranque autorizada: `dotnet run --project MecaniCar360.csproj --launch-profile https -- --Arranque:ModoAceptacion=true`. Este comando **abre SQL**; no ejecutarlo como comprobación sin autorización. El modo de aceptación no desactiva Google ni impide las escrituras del login.

No es necesario cambiar credenciales, `CallbackPath` ni autorizaciones para corregir este desajuste externo. La configuración de Google Cloud no se ha inspeccionado ni modificado aquí; la validación OAuth real sigue pendiente. Google permanece exclusivo para cuentas CLIENTE elegibles sin perfiles internos vigentes; la vinculación conserva la reautenticación en el portal.

Referencia: [documentación oficial de Google sobre OAuth para aplicaciones web](https://developers.google.com/identity/protocols/oauth2/web-server#authorization-errors-redirect-uri-mismatch).

### Menú personal

El encabezado mantiene nombre y notificaciones. **Mi cuenta** agrupa Mis datos para CLIENTE habilitado con sus permisos, seguridad y cierre de sesión. Agregar/cambiar contraseña del cliente envía el enlace mediante el POST existente; las cuentas locales que usan Account conservan su formulario con contraseña actual. Recuperar contraseña permanece en Login. No se ofrece vinculación Google. La seguridad local del cliente se consulta en `/SeguridadCliente/Cuenta`. Cerrar sesión conserva POST y antiforgery.

Comprobar con Tab, Enter, flechas y Escape el desplegable en escritorio y móvil. La revisión de marcado y los tests no sustituyen esta aceptación en navegador.

```powershell
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration CierreB -p:UseAppHost=false --filter 'FullyQualifiedName!~OnboardingSqlIntegrationTests' -v:q
git diff --check
```

No habilitar opt-in de integración ni ejecutar todos los proyectos indiscriminadamente. Resultado del 15/10: build 0 errores, 26 CS8618; 221 tests seleccionados aprobados, modelo/snapshot alineados. No se ejecutó SQL. Clasificación: [ADVERTENCIAS-1.0.md](ADVERTENCIAS-1.0.md).

| Síntoma | Comprobación mínima | Qué evitar |
|---|---|---|
| Sin conexión HTTP | Proceso, puerto, entorno y log sanitizado del host autorizado | Reiniciar instancias ajenas o cambiar conexión a otra base |
| 503 de integridad | Incidente, accesibilidad SQL, esquema/baseline y versión por lectura autorizada | Reparación automática, eliminación de datos, recalcular hashes |
| Acceso denegado | Cuenta activa, patente efectiva, ownership/asignación; retornar por Account/Inicio | Ampliar permisos o bypass para ocultar el problema |
| Correo no llega | UrlBase presente, parámetros SMTP, resultado operativo sanitizado | Repetir envíos masivos, imprimir token/contraseña o asumir entrega por respuesta pública neutra |
| Google no disponible | Comportamiento esperado: proveedor temporalmente deshabilitado; usar acceso local | Intentar habilitarlo con claves o vincular por coincidencia de correo/DNI |
| Error de negocio | Guardar mensaje y pasos con IDs ficticios; comprobar estado vigente | Reintentar escrituras a ciegas o editar SQL manualmente |

## Sesión manual por perfil

Usar la matriz canónica [ACEPTACION-1.0.md](ACEPTACION-1.0.md), IDs AC/AD/CO/ST/CL/PV y grupos V-A–V-G. Antes de mutar datos, autorizar un escenario separado y registrar IDs en manifiesto privado externo. Login puede registrar auditoría; no equivale a consulta sin efectos. No se han confirmado aquí cuentas disponibles por rol.

| Perfil | Secuencia concreta | Esperado |
|---|---|---|
| ADMIN | Login → Inicio/Admin → menú → Dashboard → Personas y cuentas → buscar → detalle → asignación de roles existentes → Marca/Modelo/Detalle → Auditoría/Reportes → salir | Entradas autorizadas, datos legibles, retorno funcional; CLIENTE protegido del circuito de roles y último ADMIN protegido en pruebas autorizadas |
| STOCK | Login → Repuestos → detalle/movimientos/proveedores → ingreso de existencias autorizado; comprobar rechazo del mantenimiento de fichas reservado a ADMIN | Errores visibles conservan entrada; existencia deriva de movimiento; inactivos no llevan a enlaces incompatibles |
| CAJA | Login → Clientes → cliente/vehículo → turno confirmado → recepción y generación de OT → seguimiento → factura/pago/entrega tras trabajo mecánico | Titularidad correcta, ingreso/OT únicos; no puede asignar mecánicos; no factura/entrega antes de requisitos; saldo y egreso coherentes |
| MECANICO | Login → pendientes/asignadas → tomar voluntariamente OT disponible sin asignar, o abrir OT asignada directamente por ADMIN → diagnóstico/evidencias → presupuesto/repuestos → enviar → reparar/finalizar tras aprobación | Sólo OT permitida; no tomar OT ocupada por otro mecánico; consulta técnica sin datos comerciales; mensajes claros y estados/historial coherentes |
| CLIENTE | Login → Mis datos/vehículos/turnos/órdenes → presupuesto propio → decidir → factura/garantía/calificación → seguridad de cuenta | Sólo recursos propios; acciones locales de contraseña según estado real; no acceso ajeno ni duplicación de cuenta |

Ejecutar un camino aprobado y uno rechazado sobre registros diferentes. En el rechazado comprobar motivo y factura sólo de diagnóstico según regla existente. Importes: pago parcial, saldo final y rechazo de sobrepago; no realizar una transacción bancaria real.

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
(posición 22 de las 23 migraciones actuales). Su presencia en código no demuestra aplicación en una instalación. Antes de iniciar esta versión,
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
La atención inmediata consume la franja en la que ocurre y debe estar entre la primera y última recepción.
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

1. Instalar SDK .NET 8 y SQL Server accesible. Restaurar con `dotnet restore MecaniCar360.csproj` y compilar CierreB. La configuración pertenece al `.csproj`, no asumir que existe en la solución. Para herramientas EF usar `dotnet ef --version`; si falta, instalar explícitamente una versión compatible, por ejemplo `dotnet tool install --global dotnet-ef --version 8.0.2`. No actualizar herramientas existentes a ciegas.
2. Configurar externamente `ConnectionStrings:DefaultConnection` con la instancia y base nuevas autorizadas. Usar User Secrets en Development o `ConnectionStrings__DefaultConnection` temporal. La configuración versionada contiene una referencia de equipo local que **no debe usarse como destino predeterminado por un colaborador**. Nunca pegar conexiones privadas ni claves SMTP en documentación, commits o capturas. Configurar el destinatario ADMIN y SID reales según la sección de activación; consultar `whoami /user`. No existe contraseña ADMIN inicial.
3. Verificar el certificado: `dotnet dev-certs https --check --trust`. Si no está disponible/confiado, su instalación o confianza requiere intervención local explícita (`dotnet dev-certs https --trust`). No omitir validaciones HTTPS para resolverlo. Puerto 7175 libre; `localhost` sólo sirve en ese equipo.
4. Con la aplicación detenida, confirmar instancia/base con el operador SQL y que el destino nuevo no contiene datos. Fijar `$env:ASPNETCORE_ENVIRONMENT = 'Development'` si se usan User Secrets. `Data/MecaniCarContextDesignFactory.cs` carga configuración sin iniciar MVC/seed. Revisar y aplicar sólo el objetivo actual:

```powershell
dotnet ef migrations script 0 20261120023415_ExcepcionesVehiculoCompatibilidadRepuestos --project MecaniCar360.csproj --startup-project MecaniCar360.csproj --configuration CierreB --output "$env:TEMP/MC360-instalacion-revision.sql"
# Después de revisar el script, confirmar destino y autorizar la escritura:
dotnet ef database update 20261120023415_ExcepcionesVehiculoCompatibilidadRepuestos --project MecaniCar360.csproj --startup-project MecaniCar360.csproj --configuration CierreB
```

No reutilizar/sobrescribir un script de revisión anterior: elegir otra ruta si ya existe. Las migraciones son 23; no generar una nueva ni eliminar las históricas. El comando EF escribe exclusivamente en el destino de la configuración efectiva, por lo que la comprobación del paso 4 es obligatoria.

5. Antes del primer seed: ejecutar `scripts/backup.ps1` con `-ConnectionString` SecureString y `-ServerBackupDirectory` del servidor, siguiendo [backup-restore.md](backup-restore.md). El script usa COPY_ONLY/CHECKSUM y VERIFYONLY; conservar ruta, tamaño, SHA-256 y copia adicional verificada. No incluir el `.bak` en Git.
6. Inicializar una única línea base sobre el esquema nuevo, con backup ya verificado y ventana exclusiva. Estos comandos son operaciones autorizables, **no diagnósticos sin escritura**:

```powershell
dotnet run --project tools/Integridad/Integridad.csproj -- inicializar --proyecto . --backup '<ruta del backup accesible para SQL Server>' --confirmar-linea-base --sin-escrituras
dotnet run --project tools/Integridad/Integridad.csproj -- verificar --proyecto .
```

Exigir código 0 e integridad válida. Si hay baseline previa/parcial o error, detenerse; no recalcular ni reparar automáticamente.

7. Con todas las migraciones aplicadas y la integridad válida, iniciar una vez el bootstrap normal autorizado: `dotnet run --no-build --project MecaniCar360.csproj --configuration CierreB --launch-profile https -- --Arranque:ModoAceptacion=false`. Este arranque puede migrar y crear seguridad, ADMIN pendiente y catálogo inicial; **no es sólo lectura**. Confirmar esquema objetivo antes de invocarlo. Verificar integridad posterior y ADMIN pendiente, luego detener este host con Ctrl+C y volver al arranque de aceptación. No hay garantía de atomicidad de todo el seed como una única operación; ante fallo conservar estado y diagnosticar.
8. Emitir el enlace ADMIN desde la consola elevada autorizada mediante el comando documentado arriba; activa SMTP real sólo con autorización. Completar navegador y login sin registrar token/contraseña. Después crear cuentas y datos por formularios normales, con autorización por escenario.

No se probó una instalación nueva de un colaborador durante esta revisión. Tampoco se verificaron servidor, certificado, permisos, respaldo ni estado de una base. Para actualizar una instalación existente: backup previo de datos y evidencias, script entre migraciones efectivamente aplicadas y objetivo, revisión de compatibilidad y ejecución autorizada; no seguir la inicialización de baseline de una instalación nueva.
