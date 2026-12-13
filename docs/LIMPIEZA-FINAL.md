# Limpieza integral — 11/12/2026

Rama revisada: `refactor/limpieza-final-mecanicar360`, base Git `49d6bbe`. Se conservaron los cambios locales previos. Sin staging, commits ni push. La revisión combina consumidores C#, Razor, DI, convenciones MVC/EF, pruebas y configuración; una búsqueda sin coincidencias no se consideró por sí sola prueba de código muerto.

## A. Código eliminado

La retirada de Google ya estaba implementada al comenzar: controlador y servicio exclusivos, helpers de configuración/identidad, entidad IdentidadExterna, enum de proveedor, dos vistas, relaciones/configuración EF y configuración OAuth. Se conservaron la autenticación local, invitaciones, recuperación y las migraciones históricas. Las pruebas exclusivamente Google se sustituyeron o retiraron en ese trabajo previo; las regresiones locales y de rutas Google inaccesibles permanecen en `AutenticacionLocalExclusivaTests.cs`.

En esta intervención se retiraron ocho métodos sin consumidores del proyecto, sin entradas MVC/EF ni contratos de interfaz:

| Archivo en Services/ | Métodos retirados | Circuito que permanece |
|---|---|---|
| SessionManager.cs | EstaAutenticado, ObtenerPersonaId, ObtenerUsername | ObtenerUsuarioId y gestión de claims/sesión |
| AuditoriaService.cs | RegistrarLoginExitosoAsync | IniciarSesionAuditadaAsync registra el inicio y su sesión |
| AgendaService.cs | ObtenerHorariosDisponiblesAsync | ObtenerDisponibilidadAsync con cupos |
| StockService.cs | HayStockAsync | Análisis de disponibilidad y controles transaccionales |
| IngresoVehiculoService.cs | VehiculoEstaEnTallerAsync | Validaciones reales de recepción |
| NotificacionService.cs | ObtenerNoLeidasAsync | Consultas autorizadas utilizadas por el controlador |

También se retiró `InicioOperativoViewModel.VerDetalleOrden` y su cálculo en `InicioOperativoService`: ninguna vista ni consumidor utilizaba ese indicador. Los accesos del inicio sí tienen consumidores y se conservaron. Se quitaron imports sobrantes de `OnboardingClienteTests.cs`.

## B. Código simplificado y elementos conservados

TurnoService y VehiculoService repetían la consulta de persona activa. Sus seis llamadas reutilizan ahora `PermisoService.ObtenerPersonaActivaIdAsync`, con los mismos filtros de usuario/persona activos. No cambia la autorización ni la titularidad; desaparecen dos helpers privados duplicados.

No se eliminaron controladores por ausencia de llamadas C#, fábricas EF invocadas por herramientas, componentes registrados por DI ni interfaces consumidas por el framework. Los seis JavaScript propios tienen referencias en vistas. Las referencias NuGet explícitas examinadas incluyen correcciones de dependencias transitivas (SqlClient, EF y PDFsharp), por lo que no se retiraron por ausencia de imports.

Patrones conservados con consumidores reales:

- Strategy: FacturaService utiliza PagoStrategyFactory y DescuentoStrategyFactory.
- State: OrdenTrabajoService, DiagnosticoService y PresupuestoService utilizan OrdenStateService.
- Composite: PermisoService construye FamiliaPermiso/PatentePermiso y recorre el árbol de permisos.
- Observer: PresupuestoService utiliza OrdenSubject; EmailOrdenObserver permanece integrado.

No se restauraron Facade/Memento ni se agregó Singleton.

## C. Propuestas que requieren autorización

El modelo vigente es Usuario → Persona → PersonaRol → Rol → RolFamilia → Familia → FamiliaPatente → Patente, con jerarquía de familias. Se consideran vigencia y actividad. La asignación operativa de roles está separada del mantenimiento estructural, actualmente bloqueado por PoliticaSeguridadEstructural.

`PersonaService.CambiarAsignacionInternaAsync` conserva permisos, exclusión de CLIENTE, transacción, mutex, protección del último ADMIN y auditoría. `UsuarioService.CambiarEstadoAsync` revalida bajo bloqueo: no es duplicación eliminable. Los controles de controladores y servicios también se conservan. PermisosVista sólo cachea presentación durante la petición.

| Prioridad | Propuesta y archivos | Beneficio | Riesgo y condición |
|---|---|---|---|
| 1 | Resolver TieneAlgunoAsync con una sola carga en Services/PermisoService.cs | Evitar recargar el mismo grafo por cada patente alternativa | Medio: preservar bypass ADMIN, CLIENTE pendiente, actividad y semántica de alternativas; no introducir caché persistente ni eliminar revalidaciones bajo bloqueo |
| 2 | Cargar familias por lotes en ConstruirComponentesAsync, mismo archivo | Reducir consultas por nodo | Medio: preservar ciclos, nodos inactivos, tracking y resultados; requiere comparación de permisos efectivos y consultas SQL aisladas |
| 3 | Retirar implementación de ABM estructural deshabilitada en RolService, SeguridadService, RolController y SeguridadController | Menor superficie de mantenimiento | Medio/alto: decisión funcional previa; mantener rechazo explícito y no tocar asignación de roles, datos persistidos ni Composite |
| 4 | Separar responsabilidades de InicializadorBD sin cambiar su algoritmo | Facilitar revisión de roles, catálogos y bootstrap | Alto para una limpieza: puede afectar instalación y transacciones. Diferir hasta después de la demostración |
| 5 | Resolver destino de APIs sin consumidores actuales en DominioVehicularService (transferencia/finalización de titularidad) y getters administrativos | Reducir contratos residuales | Medio: son capacidades de negocio; no borrarlas sin confirmar alcance y consumidores futuros |

No se propone sustituir roles/familias/patentes por roles fijos ni extender DVH/DVV durante esta limpieza. Servicios extensos como OrdenTrabajoService merecen separación sólo con un objetivo funcional concreto; su longitud no demuestra un defecto. No se acreditó otra entidad prescindible que justifique una nueva migración.

## D. Validaciones y límites

### Base local

Destino autorizado y reconfirmado: instancia `BOOK-JKTL5UI49E\CABRALPEDRO`, base `MecaniCar360`, ONLINE. Se compararon los identificadores aplicados con los archivos: 27 iniciales y únicamente `20261211235813_RetirarIdentidadesExternasGoogle` pendiente. La tabla eliminada tenía cero filas. No había sesiones de usuario activas escritoras; una sesión interna BRKR TASK se identificó como proceso del sistema y no se intervino.

Se aplicó únicamente esa migración, sin respaldo previo por autorización expresa, sin recrear la base ni ejecutar seed. Resultado: 28 migraciones, IdentidadesExternas ausente, 15 conjuntos DVV e integridad válida antes/después. La comparación de tablas/columnas, tipos, longitudes, precisión/escala y nulabilidad del resto del esquema fue idéntica. No se detectaron FKs ni CHECK deshabilitados o no confiables. No se modificaron otras bases ni se recalculó la línea base.

La comparación acredita el esquema restante y la verificación acredita los conjuntos protegidos; no equivale a un hash de todas las filas de todas las tablas. Down recrearía una tabla vacía, no recuperaría identidades eliminadas.

### Pruebas ejecutadas

| Verificación | Resultado |
|---|---|
| Grupo 1: compilación CierreB y regresiones focalizadas | 0 errores/advertencias; 140 aprobadas, 0 fallidas/omitidas |
| Grupo 2: compilación CierreB y regresiones focalizadas | 0 errores/advertencias; 143 aprobadas, 0 fallidas/omitidas |
| Rebuild de MecaniCar360.sln, Debug | 0 errores, 0 advertencias |
| Suite .NET sin SQL | 886 aprobadas, 0 fallidas, 0 omitidas |
| JavaScript forms, horarios, catálogos y navegación | 29 aprobadas, 0 fallidas/omitidas |
| Infraestructura E2E sintética | 22 aprobadas, 2 fallidas por política de ejecución PowerShell |

Las dos pruebas bloqueadas son deployment-inventory y safe-copy: Windows rechazó `verify-inventory.ps1` y `verify-safe-copy.ps1` antes de ejecutarlos. No se cambió la política ni se declararon aprobadas. La invocación inicial mediante npm.ps1 también fue bloqueada; las pruebas Node se invocaron directamente. Para completar estas dos comprobaciones se necesita autorizar su ejecución temporal en PowerShell y repetir sólo esos dos archivos de prueba.

La suite .NET excluyó explícitamente OnboardingSqlIntegrationTests y FacturacionCircuitoSqlIntegrationTests; los opt-ins SQL/E2E permanecieron en cero. No se ejecutaron campañas SQL, host funcional, SMTP ni aceptación de negocio en navegador. El Chromium sintético sólo renderizó contenido local sin host ni SQL. Por tanto, estas pruebas no sustituyen la aceptación manual del circuito completo.

Comandos finales: `dotnet build MecaniCar360.sln --configuration Debug -t:Rebuild --no-restore -p:UseAppHost=false -v:q`; `dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration Debug --no-build --no-restore --filter 'FullyQualifiedName!~OnboardingSqlIntegrationTests&FullyQualifiedName!~FacturacionCircuitoSqlIntegrationTests' -v:q`.


## Validación final previa a commit y PR

### Infraestructura: bloqueo resuelto

Se inspeccionaron verify-inventory.ps1, verify-safe-copy.ps1 y sus dependencias E2E.Despliegue.ps1, E2E.CopiaSegura.ps1 y E2E.SafeCopy.cs. Crean y limpian exclusivamente fixtures TEMP con GUID; validan el directorio padre antes del borrado recursivo. Las junctions sintéticas se retiran sin borrar sus destinos. El único archivo del repositorio copiado es favicon.ico, abierto para lectura. No ejecutan SQL, despliegues ni modificaciones de ACL.

Con autorización explícita se ejecutaron únicamente deployment-inventory.test.mjs y safe-copy.test.mjs mediante PowerShell -NoProfile -ExecutionPolicy Bypass, limitado al proceso e hijos: **2 aprobadas, 0 fallidas, 0 omitidas, código 0**. La primera invocación aprobó ambos tests pero tuvo un error de escape al propagar el código de salida; se corrigió sólo el comando y se repitieron ambos correctamente. No se modificaron scripts ni la política permanente. Las 22 anteriores más estas 2 completan la evidencia de las 24 pruebas sintéticas, en ejecuciones separadas.

### Integración SQL: clasificación y autorización pendiente

No se abrió ninguna conexión SQL durante esta revisión.

| Suite/herramienta | Efectos reales | Estado para este cierre |
|---|---|---|
| ConcurrencyTests: núcleo, transiciones, SEC05, SEC08, ADMINACT y CUPOS | Inserta fixtures y claim; modifica negocio, auditoría e integridad mediante EF/servicios; prueba rollback y concurrencia. No crea/elimina la base ni limpia automáticamente la campaña | Candidata a base nueva, identidad restringida y una sola invocación; filtros definitivos a confirmar antes de ejecutar |
| ConcurrencyTests CATALOGOS | Altas/modificaciones/bajas de compatibilidades y fixtures; exige propósito CATALOGOS | Bloqueada para preparación histórica actual: CatalogosMigrationProbe exige que la última migración sea la de Catálogos, ahora hay 28. No usar prepare-catalogos ni rollback-catalogos sin revisar su compatibilidad |
| OnboardingSqlIntegrationTests | Crea/modifica cuentas e invitaciones; limpia fixtures y auditorías mediante EF | Bloqueada: exige expresamente InitialCatalog=MecaniCar360. No ejecutar; adaptar guard a aislamiento requiere autorización separada |
| FacturacionCircuitoSqlIntegrationTests | Crea el circuito, factura, pago/bonificación, entrega y garantía; elimina sus fixtures al finalizar | Sólo destino nuevo aislado. El guard rechaza MecaniCar360, pero no basta como aislamiento estricto por sí solo; verificar instancia, GUID y exclusividad externamente |
| ConcurrencySetup prepare | CREATE DATABASE, migraciones vigentes, backup verificado, inicialización de integridad, seed ficticio y marcas técnicas | Requiere autorización; no concede permisos automáticamente ni elimina bases ante fallos |
| Preparadores E2E y pruebas Playwright | Preparación de esquema/cuentas y escrituras de navegador | No ejecutados; no reutilizar bases E2E antiguas ni campañas cerradas |

Destino propuesto, **no creado ni comprobada aún su inexistencia**: `BOOK-JKTL5UI49E\CABRALPEDRO / MecaniCar360_Concurrency_dfc0266b26204d5285315db86d258536`.

Procedimiento pendiente de aprobación: comprobar identidad preparadora, instancia, inexistencia del nombre y permisos/espacio; compilar las herramientas actuales con opt-ins cero; ejecutar el modo general prepare una sola vez; comprobar 28 migraciones, 15 conjuntos válidos, marcas y claim cero. Preparación con operador autorizado; ejecución posterior con una identidad Windows real distinta y restringida, sin acceso a MecaniCar360. Permisos mínimos sólo en el destino: CONNECT, VIEW DEFINITION y SELECT/INSERT/UPDATE/DELETE en dbo; sin db_owner ni permisos administrativos. No se concedieron permisos en esta revisión.

Comando propuesto, **NO EJECUTAR antes de autorización y preflight** desde la raíz del repositorio:

```powershell
$env:MC360_CONCURRENCY_RUN_ID='dfc0266b26204d5285315db86d258536'
$env:MC360_CONCURRENCY_CONNECTION='Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=MecaniCar360_Concurrency_dfc0266b26204d5285315db86d258536;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False'
$env:MC360_CONCURRENCY_EXECUTE='0'
$env:MC360_INTEGRATION_12C1='0'
$env:MC360_CIRCUITO='0'
$env:MC360_E2E_EXECUTE='0'
dotnet run --project tests/MecaniCar360.ConcurrencySetup/MecaniCar360.ConcurrencySetup.csproj --configuration CierreB -- prepare --confirm-create-isolated
```

Conservar base, backup, manifiestos y TRX después de ejecutar. No reutilizar claims ni borrar/restaurar automáticamente. No mezclar la suite de facturación con una campaña de claim sin definir previamente el orden y destino; la primera autorización puede limitarse a preparar la base, sin ejecutar tests ni conceder permisos.

### Checklist funcional pendiente de navegador

Usar entorno aislado autorizado, cuentas ficticias ADMIN, CAJA, MECANICO, STOCK y dos CLIENTE, contextos independientes y transporte de correo simulado. Confirmar configuración y procesos automáticos antes del arranque. Todos los casos están PENDIENTES; incluso login/logout escribe auditoría. Guardar por caso: perfil, IDs ficticios, estado anterior/posterior, mensaje visible y captura sin tokens, cookies ni contraseñas.

| Caso | Perfil y recorrido | Aprobación esperada |
|---|---|---|
| F01 Acceso local | Visitante: /RegistroCliente/Index → enlace recibido → activación; /Account/Login por usuario y correo; logout y nuevo login | Una cuenta, validaciones correctas, inicio por perfil; credenciales incorrectas no autentican |
| F02 Invitación/recuperación | CAJA: ficha de cliente → invitación; CLIENTE: activación, /SeguridadCliente/Cuenta y /SeguridadCliente/Recuperar | Enlace consumible una vez; vencido/usado rechazado; respuesta pública neutra y contraseña nueva válida |
| F03 Autorización | ADMIN: asignación interna por flujo existente; otros perfiles: URL directa y POST de operaciones restringidas | Permisos efectivos, protección último ADMIN y propiedad; ABM estructural de roles/familias/patentes sigue rechazado incluso con ADMIN, conforme política actual |
| F04 Turno/recepción | CLIENTE: portal → vehículo propio → turno; CAJA: agenda → /IngresoVehiculo/Registrar?turnoId=ID | Confirmado automático, cupos respetados; recepción única genera OT; intento repetido rechazado |
| F05 Trabajo técnico | MECANICO: /OrdenTrabajo/Pendientes → tomar OT; ADMIN: asignar otra OT desde su acción de asignación | MECANICO toma disponible; ADMIN asigna directamente; CAJA no asigna, tampoco por POST directo; OT ajena no editable |
| F06 Presupuesto | MECANICO asignado: diagnóstico → presupuesto manual/mixto → enviar; CLIENTE propietario: /Presupuesto/Propio?ordenTrabajoId=ID → aprobar | Versión y totales correctos; CLIENTE B y ADMIN no sustituyen la aprobación del propietario; no duplicar stock al repetir |
| F07 Reparación/factura | MECANICO: iniciar/finalizar con requisitos satisfechos; CAJA: factura con descuento válido → /Factura/RegistrarPago?facturaId=ID → entrega | No avanzar sin requisitos; importes decimales, saldo y vuelto correctos; pago/entrega no duplicados; stock/lotes coherentes si se utilizan repuestos |
| F08 Auditoría | ADMIN con AUDITORIA_VER: /Auditoria/Index, /Auditoria/Sesiones y detalles; otros perfiles sin permiso por URL directa | Filtros combinables, páginas y detalles de sólo lectura; sesión asociada; toma y asignación distinguibles; factura conserva descuento; dashboard sin eventos |
| F09 Google ausente | Login/cuenta sin botones Google; GET/POST /GoogleCliente/Ingresar, /GoogleCliente/Vincular, /GoogleCliente/Callback y /signin-google | 404 sin redirección OAuth ni cookie externa; acceso local intacto |

No enviar POST manuales sin antiforgery válido para afirmar autorización: comprobar que el rechazo procede del permiso y no solamente de CSRF. Al terminar, verificar DVH/DVV en la base aislada con autorización, sin recalcularlo.

### Estado de cierre

Sólo documentación modificada en esta continuación; no se repitió build/suite .NET porque no cambió código desde el Rebuild limpio y las 886 pruebas aprobadas. No hubo SQL ni aceptación funcional real. Pendientes: autorización de preparación aislada, resolución del destino de onboarding y del preparador histórico CATALOGOS, ejecución SQL seleccionada y checklist de navegador. No declarar validación integral terminada ni PR lista para aprobación mientras esos resultados no estén disponibles. No se realizó staging, commit ni push.

## Cierre verificado de limpieza — 12/12/2026

Esta actualización sustituye los pendientes de preparación/concurrencia del apartado anterior, que se conserva como antecedente. No convierte el checklist de navegador en aprobado ni reabre las propuestas de optimización de la sección C.

### Alcance y estado Git

Rama `refactor/limpieza-final-mecanicar360`, HEAD `49d6bbe205a020d95a106f28804872212f813ddd`, índice vacío. Los commits `445ea93`, `6a122bc` y su integración `49d6bbe` ya retiraron código sin consumidores, enums y Facade/Memento; no se restauraron ni se repitieron esas eliminaciones. Strategy, State, Composite y Observer conservan consumidores en FacturaService, OrdenTrabajoService/PresupuestoService y PermisoService.

El diff pendiente comprende la retirada definitiva de Google (incluidos modelo, consultas de habilitación/presentación de cuentas y pruebas exclusivas), migración `20261211235813_RetirarIdentidadesExternasGoogle`, ocho métodos sin consumidores, el indicador de presentación sin uso y la reutilización de `ObtenerPersonaActivaIdAsync` por turnos/vehículos. Este helper conserva filtros de usuario/persona activos y devuelve la misma proyección escalar; no amplía titularidad ni permisos. La migración Up elimina solamente IdentidadesExternas; Down recrea su estructura vacía, no recupera datos. Las migraciones anteriores se conservan.

Durante la primera campaña se corrigieron además dos problemas concretos: la expectativa SQL obsoleta que confundía toma voluntaria con asignación administrativa, y el segundo rollback de recepción que sustituía la excepción original. El servicio de órdenes no cambió sus eventos. Recepción conserva la transacción y su liberación; omite el rollback de una transacción ya completada y conserva ambas excepciones si falla una reversión necesaria. Tres pruebas sin SQL cubren esos caminos.

### Evidencias inspeccionadas, sin nuevas conexiones SQL

Carpeta de resultados: `C:\MC360-TestRunner\resultados\campana-bf3c59c872e8403189178d471c4363fc`.
Paquete: `C:\MC360-TestRunner\campanas\bf3c59c872e8403189178d471c4363fc`.
Destino registrado: `BOOK-JKTL5UI49E\CABRALPEDRO / MecaniCar360_Concurrency_bf3c59c872e8403189178d471c4363fc`.

Se leyó directamente el XML TRX: **6 resultados, 6 Passed, 6 nombres únicos, 6 testId únicos y 0 ErrorInfo**; no hay fallidos ni omitidos. Coincide con resumen.json y stdout.log (aproximadamente 20 segundos). stderr.log está vacío. estado.json registra código VSTest 0, ErrorEjecucion null, ErroresEvidencia vacío y Execute=0.

| Escenario | Resultado TRX | Garantía ejercitada por el código de prueba |
|---|---|---|
| Toma_ContraTomaOAsignacion(false,false) | Passed | Un ganador, toma voluntaria y actor correcto |
| Toma_ContraTomaOAsignacion(false,true) | Passed | Orden inverso entre tomas; un ganador y actor correcto |
| Toma_ContraTomaOAsignacion(true,false) | Passed | Gana la toma frente a asignación; ORDEN_TOMADA |
| Toma_ContraTomaOAsignacion(true,true) | Passed | Gana ADMIN; MECANICO_ASIGNADO y actor administrativo |
| FalloDespuesDeDml_RevierteTodo("recepcion",false) | Passed | Excepción original inyectada después de DML y snapshot posterior idéntico |
| FalloDespuesDeDml_RevierteTodo("recepcion",true) | Passed | Fallo antes de commit, integridad mantenida dentro de la transacción y snapshot posterior idéntico |

La prueba exige un único evento entre toma/asignación para esa OT. Los snapshots de rollback comparan filas, historiales, auditoría y verificadores antes/después. Esa igualdad está acreditada por la aserción aprobada, no por una exportación independiente de todos los snapshots.

preflight.json registra identidad real MC360Runner, acceso a MecaniCar360=0, claim inicial=0, 28 migraciones y 15 conjuntos válidos. sql-final.json, estado.json e integridad-final.log coinciden: **claim=1, migraciones=28, conjuntos=15, INTEGRIDAD=Valida**. Son resultados persistidos de aquella ejecución, corroborados en archivos; no se comprobó el estado vivo de SQL durante este cierre. No se repitió ninguna campaña ni se restableció el claim.

### Hashes y conservación

Los **29 archivos** enumerados en hashes-evidencias.json coinciden en ruta, tamaño y SHA-256, incluidos los 16 JSON conservados del harness. Los inventarios copiados a resultados coinciden con **160 archivos de bin** y **75 de la herramienta de integridad** del paquete. Los 160 binarios/archivos del origen local CierreB coinciden también con el inventario ejecutado.

| Archivo | SHA-256 comprobado |
|---|---|
| concurrencia.trx | `FF9919B1585CB55892A461C7ED5A98733C897ACAFDDD8BEDB4D9865B68A80385` |
| resumen.json | `9B0CB6D2FF08E513C4488C4405DA3201D7A7B0B690797ECD71A3B121EF787801` |
| sql-final.json | `B696B7A8966C825A0A36ED7AAC2B6DE944EDA67D879C1ED0C716BD150625994B` |
| estado.json | `00E5DA87AC1C0547747D154226FBA120E9F817F07A9682A032D2B6DCE2C306EB` |
| hashes-evidencias.json | `9F9279BFC33CEB1BD59F8B80D4FB651193DAEBAA3533DFBC22BB776F2F51B173` |
| MecaniCar360.ConcurrencyTests.dll | `D569E9D9E851A2D00AFB3C0D4F9BDC5F623DD334DDB58F3CE3E1B74CF3545275` |
| MecaniCar360.dll | `7C23B10181BC06F99B424EE3D865EA3664BCCD8F7221ECE6C5617D8B0216849C` |

estado.json no está cubierto por el manifiesto de ejecución: se escribió después. Su hash y el del propio manifiesto se calcularon en esta revisión; no deben presentarse como hashes registrados al ejecutar. Los hashes permiten comparar los archivos disponibles, no constituyen una firma externa ni garantizan inmutabilidad absoluta. stdout.log conserva algunos caracteres acentuados mal decodificados; no se editó y los nombres/resultados relevantes son legibles. El TRX y JSON no muestran esa discrepancia en los campos comprobados.

### Correspondencia fuente, binario y commit

Las dos DLL declaran ProductVersion `1.0.0+49d6bbe205a020d95a106f28804872212f813ddd`. El árbol estaba modificado: **no son una compilación limpia de ese commit**. La referencia correcta es HEAD más el diff local de limpieza y las dos correcciones.

Se verificó el identificador de enlace DLL/PDB y los checksums de documentos del PDB contra el disco: aplicación **477 coincidentes, 0 diferentes**, harness **20 coincidentes, 0 diferentes**, suite no SQL Debug **69 coincidentes, 0 diferentes**. Los 157 documentos ausentes del PDB de aplicación son fuentes generadas de Razor bajo obj, no archivos fuente eliminados del repositorio; no se regeneraron para esta inspección. La coincidencia de los PDB y del paquete sustenta la correspondencia del código inspeccionable. No existe un commit que capture todavía el árbol completo ni un manifiesto de fuentes firmado de la ejecución; no se certifica a partir del PDB todo archivo de configuración, documentación o recurso externo.

No se detectaron cambios posteriores en los documentos fuente comparados que justifiquen repetir build o suite .NET. Se conservan los resultados reales de la intervención previa: Rebuild Debug y compilación ConcurrencyTests CierreB con **0 errores/advertencias**; **889 pruebas no SQL aprobadas, 0 fallidas/omitidas**. Son resultados de la sesión anterior, no una ejecución nueva ni un nuevo TRX de esta revisión. También permanecen las 29 pruebas JavaScript y las 24 sintéticas de infraestructura, estas últimas completadas en ejecuciones separadas según el antecedente.

### Primera campaña y alcance de cobertura

Se inspeccionó también `C:\MC360-TestRunner\resultados\campana-dfc0266b26204d5285315db86d258536\concurrencia.trx`: **71 resultados, 67 aprobados, 4 fallidos y 0 omitidos**. SHA-256: `E953547046E710AD8F9B70D52E8842E703575E13F3A54F22A720BD4D3EE2FB50`. Las cuatro fallas son exactamente las tres expectativas de auditoría obsoletas y recepción tras DML ya diagnosticadas. Este TRX permanece fallido y su campaña consumida; no se reescribe como 71/71 ni se suman las dos campañas como una ejecución homogénea.

Los seis casos nuevos cubren las regresiones SQL de las dos correcciones: incluyen también asignación administrativa ganadora y rollback antes del commit. No hay cambios de negocio adicionales posteriores que justifiquen repetir ahora los 67 casos previos. Los métodos retirados no tienen consumidores; las consultas sustituidas conservan filtros y resultado escalar. La cobertura no es universal:

- La retirada de identidad externa cambia habilitación/verificación de correo y presentación de cuenta. Las regresiones no SQL verifican rutas locales/Google ausentes, modelo y migración; **no sustituyen autorregistro, invitación, activación y recuperación completos en navegador**. F01/F02/F09 siguen pendientes según el checklist, con SMTP simulado y entorno autorizado.
- OnboardingSqlIntegrationTests fue adaptada a registro local pero continúa excluida por su protección de destino principal. Su ejecución no queda acreditada por esta campaña; no se relajó su guard. La suite SQL independiente de facturación y CATALOGOS tampoco fueron ejecutadas por estos seis casos. No hay cambios de negocio de stock/facturación/compatibilidad que exijan repetirlas sólo para este cierre.
- La aplicación previa de la migración Google y la conservación del esquema están documentadas en la sección D; no se consultaron nuevamente las bases. El backup de la campaña pasó VERIFYONLY en la preparación, pero el tamaño físico y SHA-256 del .bak seguían pendientes por permisos NTFS; esta revisión no los acredita.
- B1 sigue abierta: las barreras prueban resultados concurrentes, no observación directa de espera por bloqueos SQL. No se acredita aceptación general responsive, SMTP real ni todo el circuito del taller.

### Dictamen y pendientes de Git

**Limpieza técnica cerrada y preparada para revisión de commit/PR**, dentro de este alcance: retirada Google, código residual sin consumidores y correcciones focalizadas de concurrencia. No se identificaron bloqueantes nuevos en el diff revisado. Esto no declara terminada la aceptación funcional integral ni aprueba automáticamente una PR.

En esta revisión sólo se actualizaron LIMPIEZA-FINAL.md y enlaces de estado en testing.md y PLAN-CIERRE.md. No se ejecutó SQL, VSTest, build del proyecto ni suite de negocio. Se utilizó una utilidad temporal de inspección de PDB sin SQL. `git diff --check` aprobado. Sin staging, commit ni push.

Inventario pendiente: **58 rutas: 42 modificadas, 10 eliminaciones deliberadas y 6 nuevas**, todas sin staging. Los artefactos de las campañas permanecen fuera del repositorio y no se proponen para commit. Lista de estado al cierre:

```text
 M .agents/skills/security-review/SKILL.md
 M AGENTS.md
 D Controllers/GoogleClienteController.cs
 M Data/MecaniCarContext.cs
 D Helpers/GoogleClienteConfiguracion.cs
 D Helpers/IdentidadGoogleVerificada.cs
 M Migrations/MecaniCarContextModelSnapshot.cs
 D Models/Clases/IdentidadExterna.cs
 M Models/Clases/Usuario.cs
 D Models/Enums/ProveedorIdentidadExterna.cs
 M Models/ViewModels/AdministracionCuentasViewModel.cs
 M Models/ViewModels/CatalogoAuditoria.cs
 M Models/ViewModels/InicioOperativoViewModel.cs
 M Program.cs
 M README.md
 M Services/AgendaService.cs
 M Services/AuditoriaService.cs
 M Services/ClienteHabilitadoService.cs
 D Services/GoogleClienteService.cs
 M Services/IngresoVehiculoService.cs
 M Services/InicioOperativoService.cs
 M Services/NotificacionService.cs
 M Services/PresentacionCuentaService.cs
 M Services/SessionManager.cs
 M Services/StockService.cs
 M Services/TurnoService.cs
 M Services/UsuarioService.cs
 M Services/VehiculoService.cs
 D Views/GoogleCliente/NoDisponible.cshtml
 D Views/GoogleCliente/Seguridad.cshtml
 M appsettings.json
 M docs/ACEPTACION-1.0.md
 M docs/ADVERTENCIAS-1.0.md
 M docs/CASOS-DE-USO.md
 M docs/CONVENCIONES-VISUALES.md
 M docs/OPERACION-LOCAL-1.0.md
 M docs/PATRONES-Y-DEFENSA.md
 M docs/PLAN-CIERRE.md
 M docs/auditoria-sesiones.md
 M docs/integridad-dvh-dvv.md
 M docs/testing.md
 M tests/MecaniCar360.ConcurrencyTests/SqlConcurrencyTests.cs
 M tests/MecaniCar360.Tests/AceptacionPresentacionPrivacidadTests.cs
 M tests/MecaniCar360.Tests/AuditoriaSesionesTests.cs
 M tests/MecaniCar360.Tests/CabecerasHtmlTests.cs
 M tests/MecaniCar360.Tests/FacturacionCircuitoSqlIntegrationTests.cs
 D tests/MecaniCar360.Tests/GoogleDeshabilitadoTests.cs
 M tests/MecaniCar360.Tests/MensajesRazorTests.cs
 M tests/MecaniCar360.Tests/OnboardingClienteTests.cs
 M tests/MecaniCar360.Tests/OnboardingSqlIntegrationTests.cs
 D tests/MecaniCar360.Tests/ReautenticacionClienteTests.cs
 M tests/MecaniCar360.Tests/VALIDACION-12C1.md
?? Migrations/20261211235813_RetirarIdentidadesExternasGoogle.Designer.cs
?? Migrations/20261211235813_RetirarIdentidadesExternasGoogle.cs
?? docs/LIMPIEZA-FINAL.md
?? scripts/20261211235813_RetirarIdentidadesExternasGoogle.sql
?? tests/MecaniCar360.Tests/AutenticacionLocalExclusivaTests.cs
?? tests/MecaniCar360.Tests/RecepcionRollbackTests.cs
```
