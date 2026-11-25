# E2E local ? infraestructura, etapas 1 y 2

Estado de código al 25/11/2026: infraestructura y despliegue independiente implementados. `access.spec.ts` define seis pruebas rápidas; `circuito.spec.ts` define el circuito y dos negativos de autorización; `pending.spec.ts` conserva una prueba visual explícitamente omitida. El circuito ya no es un placeholder. No declarar su aprobación por descubrirlo o compilarlo.

El operador informó previamente preflight y seis pruebas rápidas aprobados en su entorno aislado. Esta revisión no inspeccionó TRX/reportes ni ejecutó SQL/navegador: no certifica la disponibilidad actual de base/release ni el circuito completo. CATALOGOS y sus claims no se reutilizan. Una selección sin ninguna prueba aprobada devuelve código 2 aunque Playwright devuelva cero.

## Componentes

- Playwright Test 1.65.1, Chromium y un worker; cero retries.
- `tests/MecaniCar360.E2EHost`: ejecutable exclusivo que reutiliza
  `Program.CrearAplicacion`. Sin el ejecutable, la app normal conserva sus servicios.
- El host exige `MC360_E2E_EXECUTE=1`, origen HTTPS localhost distinto de los puertos
  habituales, SQL Windows integrado/cifrado y nombre `MecaniCar360_E2E_<GUID N>`.
- Antes de MVC consulta instancia/base y marcas `MC360_E2E_Run=<GUID>` y
  `MC360_E2E_Purpose=E2E`. Rechaza marcas ausentes, principal y Concurrency.
- Exige identidad SQL restringida, sin acceso a MecaniCar360, sin privilegios
  administrativos y ?nicamente CONNECT SQL/VIEW ANY DATABASE a nivel servidor.
- Exige IDs de migraciones exactos, modelo y DVH/DVV v?lidos. No migra, no inicializa
  integridad y no ejecuta seed. `Arranque:ModoAceptacion=true` est? impuesto.
- Runner rechaza puertos ocupados y compara GUID, nonce ef?mero y PID del hijo.
  No reutiliza servidores. El endpoint `/__e2e/ready` existe s?lo en el host de pruebas;
  no contiene secretos, no autentica ni escribe. No est? en la aplicaci?n normal.

## Correo, worker y archivos

El host elimina el registro EmailService y lo reemplaza por CapturedEmail. Se conserva
la construcci?n normal del mensaje, pero el m?todo final no llama a SMTP, s?lo cuenta
mensajes en memoria sin guardar destinatario/cuerpo/token. La configuraci?n SMTP es
ficticia y se descarta la configuraci?n externa del host. No hay endpoint de buz?n.
La aceptaci?n de enlaces de onboarding queda para otra etapa; no est? cubierta aqu?.

El host elimina s?lo AusenciasTurnosWorker de su DI. No altera la clase ni la app normal.
Las revalidaciones de ausencias de los servicios siguen activas: usar fechas futuras y
no interpretar el modo r?pido como SQL de s?lo lectura (login/auditor?a tambi?n escriben).

Datos de protecci?n ef?meros por proceso; incidentes y uploads bajo
`%LOCALAPPDATA%/MecaniCar360-E2E/<GUID>/<nonce>`. Configuraci?n temporal de proceso,
sin User Secrets. Certificado HTTPS local necesario; no se instala ni cambia su confianza.
La excepci?n de certificado del navegador se limita a este origen local validado.

## Instalaci?n y comprobaciones SIN SQL

Desde la ra?z, en PowerShell:

```powershell
npm.cmd ci --prefix tests/e2e
node tests/e2e/node_modules/@playwright/test/cli.js install chromium
dotnet build tests/MecaniCar360.E2EHost/MecaniCar360.E2EHost.csproj -c CierreB -p:UseAppHost=false
npm.cmd --prefix tests/e2e run test:config
.\scripts\validar-e2e.ps1 -Descubrir
```

`test:config` verifica configuraci?n y abre ?nicamente una p?gina sint?tica local de
Chromium, sin servidor MVC ni SQL. El descubrimiento tampoco ejecuta globalSetup/login.
Los binarios del navegador se instalan por usuario: verificar disponibilidad para la
identidad que ejecute E2E; no asumir que una instalaci?n de cabra sirve a MC360E2ERunner.

## Preparacion operativa (implementada; SQL NO ejecutado)

Es un modo explicito del preparador existente, no otro harness. Los modos
Concurrency/CATALOGOS conservan su entrada habitual. PreparationBackup reutiliza
COPY_ONLY, CHECKSUM y VERIFYONLY. No hay borrado, restauracion ni reintentos.

### 1. Compilacion sin SQL

Desde la raiz:

    dotnet build tests/MecaniCar360.ConcurrencySetup/MecaniCar360.ConcurrencySetup.csproj -c CierreB -p:UseAppHost=false
    dotnet build tests/MecaniCar360.E2EHost/MecaniCar360.E2EHost.csproj -c CierreB -p:UseAppHost=false

### 2. Creacion: requiere autorizacion expresa posterior

Una sola vez, desde PowerShell elevado de BOOK-JKTL5UI49E\cabra:

    .\scripts\preparar-e2e.ps1 -ConfirmarCreacion -ConfirmarPermisos -Url https://localhost:7275

Invoca ConcurrencySetup prepare-e2e --confirm-create-isolated --confirm-grant-host.
Sin ambas confirmaciones no conecta. PREPARE se habilita temporalmente y se
desactiva en finally; los opt-ins de ejecucion permanecen en cero.

Exige operador Windows indicado, token elevado y SQL sysadmin para preparar;
nunca concede ese rol al host. MC360E2ERunner y su login Windows deben existir.
Genera un GUID una sola vez; no admite nombre ni GUID externo. Reconfirma
BOOK-JKTL5UI49E\CABRALPEDRO, master y ausencia del destino.
Escribe exclusivamente en la NUEVA MecaniCar360_E2E_<GUID>:

1. Crear base y aplicar migraciones del ensamblado actual.
2. Backup verificado del esquema antes de inicializar DVH/DVV.
3. Inicializar integridad y reutilizar inicializador normal de roles/catalogos.
   Bootstrap ADMIN queda pendiente con correo ficticio example.invalid.
   No se emite correo ni enlace.
4. Marcas Run, Purpose=E2E, PreparedBy y State=PREPARING.
5. E2EAccounts.PrepareAsync en transaccion: ADMIN, CAJA, MECANICO, STOCK,
   CLIENTE_A/B, claves aleatorias y prueba ficticia de correo verificado.
6. Comprobar IDs de migraciones, modelo e integridad.
7. Crear usuario MC360E2ERunner solo en esta base: CONNECT, VIEW DEFINITION y
   SELECT/INSERT/UPDATE/DELETE en dbo. Marcar PREPARED en la misma transaccion.

La impersonacion previa es un filtro temprano, NO sustituye login real.
Si MC360E2ERunner conserva acceso a cualquier Concurrency (incluido CATALOGOS),
se detiene ANTES de crear la base. Verificar con lectura autorizada y solicitar
por separado cualquier revocacion. No modifica permisos de otras bases/servidor.

Salida privada: C:\ProgramData\MecaniCar360-E2E\<GUID>. ACL protegida:
Administradores/SYSTEM control total; MC360E2ERunner lectura/ejecucion.
Archivos CreateNew. credentials.json contiene las seis claves ficticias:
nunca imprimir, versionar ni incluir en reportes. prepared.json entrega rutas
y destino sin claves. planned.json, backup.json, database-checks.json conservan
avance; failed.txt indica etapa/tipo de error sin texto SQL ni secretos.
Ante fallo conservar todo, detenerse y NO repetir.
El .bak queda en el destino SQL y contiene el esquema previo a fixtures, no
las seis cuentas finales. El hash de archivo requiere lectura autorizada aparte.

### 3. Preflight desde sesion Windows REAL de MC360E2ERunner

Requiere autorizacion posterior para SELECT; no inicia MVC:

    .\scripts\preflight-e2e.ps1 -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\<GUID>\prepared.json'

Comprueba Windows, ACL/lectura de credenciales, manifiesto, HTTPS, puerto libre
y Chromium bajo ESA identidad (lanzar/cerrar, sin navegar).
dotnet dev-certs https --check no instala ni cambia confianza.
El navegador acepta certificado solo para el origen local validado.

Host --preflight verifica instancia/base/GUID/proposito/PREPARED, ORIGINAL_LOGIN,
identidad efectiva, preparador diferente, permisos efectivos, aislamiento de
principal/Concurrency, IDs exactos de migraciones e integridad.
No inicia MVC, worker, seed, migraciones ni pruebas. Opt-ins permanecen en cero.
El host repite los controles antes de cada arranque real.

Pendiente verificar acceso de lectura a repo/bin/node_modules, Chromium y
certificado HTTPS con clave privada bajo MC360E2ERunner; escritura de resultados
privados en artifacts/e2e y TEMP. No cambia ACL/certificados/permisos para
resolver fallos. No publicar ni sincronizar artefactos como evidencia publica.

### 4. Primer Rapido: requiere autorizacion posterior para escrituras de pruebas

Tras PREFLIGHT_E2E_OK, misma consola MC360E2ERunner:

    .\scripts\validar-e2e.ps1 -Modo Rapido -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\<GUID>\prepared.json'

Runner inicia host propio; no reutiliza servidores. Login real de seis perfiles,
cookies normales, contextos independientes; login inicial sin trazas/capturas.
Claves nunca en argumentos de proceso. Login/auditoria pueden escribir:
Rapido NO es una consulta de lectura. No usa claims de Concurrency.

Circuito/Visual siguen pendientes, no considerarlos aprobados. No repetir
fallos automaticamente. Conservar base/backup/reportes; no hay limpieza SQL.
Cada preparacion requiere autorizacion y GUID nuevo. Vehiculos/lotes y circuito
completo corresponden a la etapa posterior.
## Evidencias y l?mites

`artifacts/e2e/<GUID>/<nonce>` (ignorado por Git, ACL privada): reporte HTML, JSON,
summary.json, capturas y trazas ante fallos, logs del host. Las trazas pueden contener
cookies/datos ficticios: no publicarlas ni sincronizarlas como material p?blico.
El login inicial no se traza; nuevas pruebas de credenciales requieren la misma cautela.
Los logs del host guardan s?lo nivel/EventId/tipo de excepci?n, nunca mensaje/estado SQL.
Browser errors guardan tipo y estado HTTP, no URL con query ni texto de consola.

El registro HTML/JSON no reemplaza verificaci?n SQL ni aceptaci?n manual visual.
No se certifica aqu? recuperaci?n de contrase?a, SMTP real, worker peri?dico,
concurrencia, accesibilidad completa ni circuito principal. Las skills test-automation,
security-review y frontend-review orientan revisiones; la ejecuci?n no depende de Codex.

## Identidad E2E exclusiva y cierre ante errores

La unica identidad autorizada es BOOK-JKTL5UI49E\MC360E2ERunner.
La fuente es la constante compilada E2EPreflight.Runner. PowerShell obtiene ese
valor mediante --runner-identity (salida local sin SQL), no de variables de entorno.
El manifiesto debe coincidir; cambiar Runner en JSON no cambia la identidad.
No se modifican MC360Runner, CATALOGOS ni sus evidencias.

Antes de preparar SQL se requiere autorizacion independiente para crear la cuenta
Windows estandar dedicada (con contrasena ingresada interactivamente), comprobar
sus grupos e inicio de sesion, crear su login Windows SQL sin roles administrativos
y verificar ausencia de acceso a principal/Concurrency. La concesion DML se realiza
solo en la nueva base E2E por el preparador autorizado. No ejecutar ahora.
La disponibilidad de Chromium, certificado HTTPS y lectura de binarios debe
verificarse desde esa nueva identidad; no se hereda del perfil de otro usuario.

El cierre intenta independientemente navegador, host propio, descriptores y los
seis archivos de sesion. No borra reportes ni SQL. execution-state.json distingue
codigo de VSTest, resultado original y errores de limpieza. Un error de limpieza
no reemplaza un fallo previo; convierte exito en fallo para no ocultar residuos.
Si el host no puede detenerse se informa; nunca se buscan ni matan otros procesos.
La base preparada se puede reutilizar sin seed/migraciones; los datos acumulados
requieren precondiciones para futuras pruebas de negocio.
## Despliegue independiente de OneDrive (pendiente de autorizacion)

Campana existente: d2fa63d8e7cd4e02979ec8b6b7edd8fb. No volver a preparar SQL.
No se cambia prepared.json, credentials.json, backups ni evidencias anteriores.

Estructura bajo C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb:

    prepared.json / credentials.json     existentes, privados, solo lectura
    releases/<version UTC>/
        deployment.json / inventory.json / acl-evidence.json
        scripts/                         preflight, runner y helpers
        host/                            DLL/runtimeconfig/deps + wwwroot
        e2e/                             specs, fixtures, Playwright y node_modules
        runtime/node.exe
        browsers/                        Chromium/headless/ffmpeg instalados
    resultados/<version UTC>/<nonce>/    reportes, logs, auth temporal y TEMP

Administradores y SYSTEM: control total. MC360E2ERunner: RX sobre releases y
dependencias; Modify solo sobre su carpeta de resultados de esa version.
El script exige cabra elevado y se detiene si la ACL actual de la campana permite
escritura general. No modifica la ACL de la campana, OneDrive ni el repositorio.
Solo crea/protege directorios nuevos. Si ya existen los padres releases/resultados,
comprueba sus ACL, sin cambiarlas. No sobrescribe una version ni limpia fallos.

El paquete copia por lista explicita: DLL/deps/runtimeconfig, runtimes, css/js/lib,
favicon, scripts de ejecucion y los tres paquetes Playwright existentes. No copia
User Secrets, appsettings, fuentes Razor, PDB, preparador SQL ni evidencias previas.
Las vistas estan compiladas. No copia staticwebassets.runtime.json con rutas de
compilacion. Usa .NET 8 instalado para todo el equipo (Program Files); no necesita
SDK en el ejecutor, salvo la comprobacion dev-certs del preflight, que si requiere
SDK instalado. El certificado HTTPS debe existir en el perfil del ejecutor; no se
exportan claves de cabra. Node y Chromium se copian; no se descargan dependencias.

Cada copia se compara por tamano/SHA-256. El inventario compara todas las rutas
exactas, tamanos y hashes, rechazando faltantes, adicionales, duplicados y reparse
points. inventory.json no se auto-hashea; su hash se informa al operador y sus ACL
impiden que el ejecutor lo reescriba. La confianza incluye operador administrador,
scripts y binarios revisados; no pretende resistir alteraciones de un administrador.
El hash del manifiesto de preparacion queda vinculado al paquete.

### Comandos propuestos, NO ejecutados

1. Tras autorizar despliegue y ACL nuevas, desde raiz del repo, cabra elevado:

    .\scripts\desplegar-e2e.ps1 -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb\prepared.json' -ConfirmarDespliegue

La salida indica <version UTC>, directorio resultados y hash del inventario.
ChromiumSource por defecto es LOCALAPPDATA/ms-playwright del operador.
Si falla, conservar todo y detenerse: no hay reintentos ni eliminacion automatica.

2. Desde MC360E2ERunner, con la version informada; no necesita acceso al repo:

    & 'C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb\releases\<version UTC>\scripts\preflight-e2e.ps1' -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb\prepared.json' -SoloArchivos

Verifica hashes/ACL, lectura privada, Razor compilado, certificado, Chromium, puerto
y escritura temporal solo en resultados. NO consulta SQL ni inicia MVC.
La comprobacion efectiva debe hacerse desde esa identidad, no desde cabra.

3. Con autorizacion posterior de lectura SQL: mismo comando sin -SoloArchivos.
4. Con autorizacion posterior de pruebas: mismo directorio, validar-e2e.ps1
   -Modo Rapido -Manifiesto <ruta anterior>.

PowerShell debe permitir estos scripts segun la politica autorizada por el operador.
No se usa Bypass ni se modifica politica automaticamente. La prueba local de
inventario puede quedar bloqueada por Restricted: informarlo, no presentarla PASS.

La validacion sin SQL confirma Razor compilado, selectores e inventario cuando la
politica lo permite. No certifica arranque SQL, HTTPS real ni ACL efectivas de un
despliegue que aun no existe. El circuito principal y Visual continuan pendientes.
## OneDrive y versiones parciales

Copy-VerifiedTree usa E2E.CopiaSegura.ps1 / E2E.SafeCopy.cs solo durante despliegue.
ReparsePoint no significa siempre enlace: se admiten exclusivamente tags Cloud
Files 0x9000001A..0x9000F01A de origen. Junctions, symlinks y tags desconocidos se
rechazan con raiz, elemento y tag. Se comprueban ancestros y ruta final por handle.
La enumeracion es acotada a cada origen permitido, sin descender por enlaces ni
por .git/.svn/.hg. No se modifica politica de OneDrive ni se elimina su atributo.

La copia abre el archivo de origen, verifica su ruta final, materializa bytes en
un destino nuevo no reparse y compara longitud/SHA-256 con el mismo handle.
Leer un placeholder puede requerir hidratacion normal de OneDrive. Si el contenido
no esta disponible o cambia, falla; no fuerza permisos ni descarga por otro medio.
Los destinos y el inventario desplegado siguen rechazando TODOS los reparse points.

ready.json se crea al final, despues de hashes, ACL y verificacion del paquete.
Preflight exige ese sello y rechaza failure.json. Un fallo conserva la carpeta;
no se continua dentro de una version parcial ni se generan sellos a mano.
El siguiente intento autorizado debe crear una version nueva con el mismo
prepared.json/base E2E. Las versiones parciales anteriores se conservan como
evidencia, sin ejecutar sus binarios ni borrar sus archivos.

Intento observado: artifacts/e2e-package/202611240229058542024/runtimes tiene
tag 0x9000E01A (Cloud Files). Es el primer origen de arbol invocado por el script
si ese publish corresponde al intento. El mensaje antiguo no guardaba la ruta.
El inventario/ACL de ProgramData requiere consulta desde operador con lectura;
un acceso denegado no demuestra que la carpeta no exista.
## Primera pasada del circuito (implementada; pendiente de ejecuci?n SQL/navegador)

`specs/circuito.spec.ts` sustituye el placeholder del circuito. Conserva las seis
pruebas r?pidas. Circuito selecciona tres pruebas: un recorrido dependiente con
8 pasos y dos rechazos por perfil. Workers=1, retries=0; no repetir mutaciones.

| Actor | Ruta/controlador real | Comprobaci?n |
|---|---|---|
| ADMIN | ConfiguracionAgenda/Index | Consulta de cupos, sin modificar configuraci?n |
| CLIENTE A | PortalCliente/NuevoVehiculo, MisVehiculos | Veh?culo propio con marca/modelo manual; patente ?nica |
| CLIENTE A | PortalCliente/NuevoTurno, MisTurnos | Consulta de horarios por Turno/HorariosDisponibles, reserva Confirmado |
| CAJA | IngresoVehiculo/Registrar?turnoId | Recepci?n y OT Pendiente; turno Finalizado presentado como Recepcionado |
| MECANICO | OrdenTrabajo/Detalle, TomarOrden; Diagnostico/Iniciar y Guardar | Toma voluntaria, Diagnostico y descripci?n visible |
| MECANICO | Presupuesto/Crear, AgregarItem, EnviarAprobacion | Servicio manual de 1000, versi?n enviada, EsperandoAprobacion |
| ADMIN/CLIENTE A | Presupuesto/Propio, Aprobar | ADMIN sin bot?n de decisi?n; propietario aprueba, OT Aprobado |
| MECANICO | OrdenTrabajo/IniciarReparacion, Finalizar | EnReparacion, horas reales 1, Finalizado |
| CAJA | Factura/Emitir, RegistrarPago, PorId; OrdenTrabajo/Entregar | Factura 1000, sobrepago 1001 rechazado, pago exacto, Entregado |
| CLIENTE A/B | PortalCliente/Vehiculo y Orden | A ve cierre y fecha de entrega; B obtiene 404 sin contenido ajeno |
| CAJA/CLIENTE B | ConfiguracionAgenda/Index | URL directa rechazada con p?gina de acceso denegado |

Fuentes: Controllers/PortalClienteController.cs, IngresoVehiculoController.cs,
OrdenTrabajoController.cs, DiagnosticoController.cs, PresupuestoController.cs,
FacturaController.cs; vistas correspondientes; Services/IngresoVehiculoService.cs,
OrdenTrabajoService.cs, PresupuestoService.cs y FacturaService.cs.
Las restricciones reales siguen en PermisoAttribute/servicios. La ausencia de un
bot?n de asignaci?n/decisi?n/entrega no acredita rechazo de un POST adulterado.

Datos: seis cuentas ya preparadas, activas y con datos personales ficticios completos.
No se crean usuarios ni cat?logos. Un veh?culo, turno, ingreso, OT, diagn?stico,
presupuesto/versi?n/item, factura y pago nuevos por recorrido. UUID en descripci?n
m?s patente aleatoria; ninguna limpieza autom?tica. Busca cupos ofrecidos en los
pr?ximos 2?15 d?as (Argentina), sin modificar reloj ni cupos. Si no encuentra,
falla antes de reservar. Recepci?n actual no exige esperar la fecha futura: se
conserva ese comportamiento y no se presenta como validaci?n de puntualidad.

STOCK no interviene en el servicio manual sin RepuestoId. Quedan pendientes la
rama de repuestos/lotes/FIFO, presupuestos mixtos, cancelaciones/ausencias,
rechazo de presupuesto, POST negativos de permisos y validaci?n visual responsive.
No se afirma conservaci?n SQL de stock ni ausencia SQL de altas de cat?logo a
partir de estas aserciones de interfaz.

Cada perfil usa un contexto independiente con el storageState del login real
realizado por run.mjs. No se alteran cookies ni credenciales. Capturas y trazas
por perfil se retienen ante fallo; pueden contener sesiones y deben permanecer
privadas. Adjunta recursos-creados con IDs, etiqueta y horario, sin credenciales.
El reporte existente conserva pasos, aprobados/fallidos/omitidos. Un fallo corta
el recorrido; los pasos posteriores no quedan aprobados. Conservar datos y
resultados para diagn?stico antes de decidir otra ejecuci?n.

El release 202611240319086566435 no contiene estos casos. Actualizaci?n posterior,
requiere autorizaci?n: operador cabra elevado, desde ra?z del repositorio:

```powershell
.\scripts\desplegar-e2e.ps1 -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb\prepared.json' -ConfirmarDespliegue
```

Conserva releases/evidencias; nuevo release sobre la misma base, sin preparador.
Desde sesi?n real MC360E2ERunner, tras preflight completo del NUEVO release:

```powershell
$release = Read-Host 'Ruta completa del nuevo release verificado'
& (Join-Path $release 'scripts\preflight-e2e.ps1') -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb\prepared.json'
if ($LASTEXITCODE -ne 0) { throw 'Preflight fallido; detenerse' }
& (Join-Path $release 'scripts\validar-e2e.ps1') -Modo Circuito -Manifiesto 'C:\ProgramData\MecaniCar360-E2E\d2fa63d8e7cd4e02979ec8b6b7edd8fb\prepared.json'
```

No ejecutar todav?a: este cambio se valida s?lo mediante build, pruebas sin SQL
y descubrimiento. No demuestra que el circuito haya pasado en navegador.
