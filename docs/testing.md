# Pruebas de MecaniCar360

## Estado de validación vigente (15/12/2026, cambios sin commit)

| Validación | Resultado |
|---|---|
| Compilación completa (`CierreB`, `-t:Rebuild`) | Sin errores ni advertencias |
| Suite no SQL (`MecaniCar360.Tests`, excluidas las integraciones SQL con opt-in) | 935 aprobadas, 0 fallidas; incluye la comparación modelo/snapshot |
| SQL sobre base descartable `MecaniCar360_Concurrency_<GUID>` (autorregistro, cierre de órdenes, ampliaciones, facturación y entrega) | 25 escenarios aprobados; DVH/DVV y claves foráneas verificados al finalizar cada uno; la base se eliminó |
| Migraciones nuevas (Up/Down/Up en base descartable; resultados previos a la consolidación) | Aprobadas, con conservación de datos; el `Down` de `CierreOrdenYMaterialRecuperable` no es seguro tras usar las funciones nuevas |
| Arnés de concurrencia con identidad restringida (28 escenarios) | No ejecutado |
| `OnboardingSqlIntegrationTests` y `FacturacionCircuitoSqlIntegrationTests` | No ejecutados (requieren opt-in y base preparada) |
| Recorridos en navegador y POST HTTP reales | No ejecutados |

Los resultados anteriores a esta fecha (campañas de octubre a diciembre de 2026) se conservan en el archivo de desarrollo y no describen la suite actual. Se distinguen siempre inspección estática, pruebas en memoria, SQL y navegador; la ausencia de una ejecución no se presenta como aprobación.

## 1. Objetivo y estrategia

Dejar una batería permanente, reproducible y trazable que demuestre pruebas unitarias, caja negra con partición de equivalencia y valores límite, y caja blanca mediante camino básico. Se seleccionaron reglas existentes; no se cambiaron reglas para facilitar los tests. Esta suite no reemplaza las aceptaciones funcionales de los bloques anteriores ni afirma cobertura total.

Checkpoint inspeccionado: `d1b88b1`. Antes del bloque no existía un proyecto de tests ni tests xUnit/NUnit/MSTest en el repositorio. Los harness temporales anteriores no se contabilizan como pruebas permanentes.

## 2. Niveles, entorno y herramientas

- Unitario: serialización/hashing de integridad y política de contraseñas.
- Unitario de contrato: DataAnnotations de puntuación de CalificacionTrabajo.
- Consistencia de metadatos: modelo EF frente al snapshot, sin conexión SQL.
- No se necesita integración contra una base temporal para los caminos seleccionados. No se ejecuta integración SQL ni navegador en esta suite.
- .NET 8; SDK de ejecución 9.0.312; xUnit 2.9.2, runner Visual Studio 2.8.2 y Microsoft.NET.Test.Sdk 17.11.1. Las versiones están fijadas en el proyecto.

Proyecto: `tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj`, incluido en `MecaniCar360.sln`. Referencia el proyecto productivo. El proyecto web excluye el código y contenido de tests de su compilación/publicación.

No se ejecuta Program, seed o migraciones. No se leen appsettings/User Secrets ni se envía correo. Las entradas de contraseña de los tests son datos ficticios, no cuentas existentes. Las fechas son fijas y el test de cultura restaura la cultura en finally. Cada test construye sus propios objetos; no depende del orden ni de recursos compartidos persistentes.

## 3. Pruebas unitarias de integridad

Código probado: [SerializadorCanonico](../Data/Integridad/SerializadorCanonico.cs). Tests: [SerializadorCanonicoTests](../tests/MecaniCar360.Tests/SerializadorCanonicoTests.cs).

| ID | Entrada/condición | Esperado | Test automatizado |
|---|---|---|---|
| UT-01 | null | `N;` | Token_Null_ProduceMarcadorNulo |
| UT-02 | string vacío frente a null | `V0:;`, DVH distintos | Token_Vacio_SeDistingueDeNull |
| UT-03 | delimitadores en campos y particiones diferentes | Longitud explícita y hashes diferentes | Dvh_DelimitadoresEnCampos_NoConfundeParticiones |
| UT-04 | `ñ🚗` | `V6:ñ🚗;`, seis bytes UTF-8 | Token_TextoMultibyte_CuentaBytesUtf8 |
| UT-05 | 12.5m, 12.50m, 12.5000m | `V5:12.50;` | Token_Decimal_UsaDosDecimalesInvariantes |
| UT-06 | Fecha fija con 7 dígitos fraccionarios y Kind distinto | Representación exacta sin conversión horaria | Token_Fecha_ConservaPrecisionSinConvertirZona |
| UT-07 | Mismos valores con es-AR y en-US | Mismo DVH y decimal invariante | Dvh_CulturasEsArYEnUs_ProduceMismoHash |
| UT-08 | Personas, clave 7, Ana; repetido | SHA-256 conocido versión 1 | Dvh_VectorVersionUno_CoincideConSha256Conocido |
| UT-09 | Claves 7 y 8 con datos iguales | DVH diferentes | Dvh_CambioDeClave_CambiaHash |
| UT-10 | Tabla Personas vacía | DVV conocido de cabecera y cero filas | Dvv_TablaVacia_CoincideConVectorConocido |
| UT-11 | Clave compuesta (1,23) frente a (12,3), y cantidad distinta | Determinismo e inequivalencia de entradas distintas | Dvv_ClaveCompuestaOCantidadDistinta_CambiaHash |

Los vectores conocidos se calcularon independientemente sobre los literales canónicos `MC360|DVH|1|V8:Personas;|V1:7;|V3:Ana;` y `MC360|DVV|1|V8:Personas;|V1:0;`. No se genera el valor esperado llamando al mismo método probado. Los ejemplos no pretenden demostrar ausencia matemática de colisiones SHA-256 ni el ordenamiento SQL: el serializador recibe filas ya ordenadas.

## 4. Caja negra: partición de equivalencia

Funcionalidad: aceptación de la propiedad entera `CalificacionTrabajo.Puntuacion` por su contrato `[Range(1,5)]`. Código: [CalificacionTrabajo](../Models/Clases/CalificacionTrabajo.cs). Se invoca `Validator.TryValidateProperty`, sin inspeccionar la implementación interna de RangeAttribute. El oráculo es el intervalo inclusivo especificado por el dominio.

Dominio: enteros representables por Int32. No se prueba conversión de texto/model binding. Para un valor inválido se espera false y exactamente un error; para uno válido, true y ningún error.

| ID | Clase | Representante | Esperado | Test |
|---|---|---:|---|---|
| BN-01 | Inválida: x < 1 | -10 | false, un error | Puntuacion_RepresentanteDeClase_ValidaSegunContrato(-10,false) |
| BN-02 | Válida: 1 ≤ x ≤ 5 | 3 | true, sin errores | Puntuacion_RepresentanteDeClase_ValidaSegunContrato(3,true) |
| BN-03 | Inválida: x > 5 | 10 | false, un error | Puntuacion_RepresentanteDeClase_ValidaSegunContrato(10,false) |

Esta prueba NO ejecuta CalificacionTrabajoService.CrearAsync: no demuestra permisos, ownership, estado Entregado, unicidad ni el CHECK SQL. La misma regla 1..5 también aparece en ese servicio, pero no se atribuye cobertura del servicio a estos tests.

## 5. Análisis de valores límite

Misma regla, dominio discreto. Frontera inferior 1, frontera superior 5. Se eligen el límite y sus vecinos inmediatos.

| ID | Posición | Valor | Esperado | Test |
|---|---|---:|---|---|
| BL-01 | Inferior − 1 | 0 | false, un error | Puntuacion_ValorEnFrontera_ValidaSegunContrato(0,false) |
| BL-02 | Inferior | 1 | true, sin errores | Puntuacion_ValorEnFrontera_ValidaSegunContrato(1,true) |
| BL-03 | Inferior + 1 | 2 | true, sin errores | Puntuacion_ValorEnFrontera_ValidaSegunContrato(2,true) |
| BL-04 | Superior − 1 | 4 | true, sin errores | Puntuacion_ValorEnFrontera_ValidaSegunContrato(4,true) |
| BL-05 | Superior | 5 | true, sin errores | Puntuacion_ValorEnFrontera_ValidaSegunContrato(5,true) |
| BL-06 | Superior + 1 | 6 | false, un error | Puntuacion_ValorEnFrontera_ValidaSegunContrato(6,false) |

## 6. Caja blanca: método seleccionado

[PasswordValidator.EsValida](../Helpers/PasswordValidator.cs) es un método real y determinista de producción, con seis decisiones de negocio y retornos tempranos. Permite aislar todos los caminos sin introducir mocks, SQL o cambios de arquitectura. Se eligió este helper en lugar de un Service con infraestructura porque contiene la política completa que interesa probar.

Orden real de decisiones: entrada null/blanca; longitud menor que 8; falta de mayúscula ASCII; falta de minúscula ASCII; falta de número según Regex `\d`; falta de símbolo según Regex `[^a-zA-Z0-9]`; aceptación. Inicializa error a string vacío y cada rechazo establece un mensaje distinto antes de devolver false. No existe else ni switch.

El grafo considera IsNullOrWhiteSpace y cada Regex.IsMatch como llamadas atómicas. No expande internamente .NET ni el motor Regex; no hay condiciones booleanas compuestas en los seis if. Se modela el flujo normal de ejecución, no excepciones de infraestructura/runtime.

## 7. Grafo de flujo y nodos

```mermaid
flowchart TD
 N1["N1: Inicio; error vacío"] --> N2{"N2: null/blanca?"}
 N2 -- Sí --> N3["N3: error obligatorio; false"]
 N2 -- No --> N4{"N4: longitud menor a 8?"}
 N4 -- Sí --> N5["N5: error longitud; false"]
 N4 -- No --> N6{"N6: falta mayúscula?"}
 N6 -- Sí --> N7["N7: error mayúscula; false"]
 N6 -- No --> N8{"N8: falta minúscula?"}
 N8 -- Sí --> N9["N9: error minúscula; false"]
 N8 -- No --> N10{"N10: falta número?"}
 N10 -- Sí --> N11["N11: error número; false"]
 N10 -- No --> N12{"N12: falta símbolo?"}
 N12 -- Sí --> N13["N13: error símbolo; false"]
 N12 -- No --> N14["N14: true; error vacío"]
 N3 --> N15["N15: salida"]
 N5 --> N15
 N7 --> N15
 N9 --> N15
 N11 --> N15
 N13 --> N15
 N14 --> N15
```

Numeración textual: N1 inicialización; N2/N4/N6/N8/N10/N12 predicados en el orden indicado; N3/N5/N7/N9/N11/N13 retornos de error correspondientes; N14 aceptación; N15 salida común sintética para unificar los siete returns.

Aristas: (1,2), (2,3), (2,4), (3,15), (4,5), (4,6), (5,15), (6,7), (6,8), (7,15), (8,9), (8,10), (9,15), (10,11), (10,12), (11,15), (12,13), (12,14), (13,15), (14,15).

## 8. Complejidad ciclomática

N = 15 nodos; E = 20 aristas; P = 1 componente conectado.

**V(G) = E − N + 2P = 20 − 15 + 2 = 7.**

Contraste: seis nodos predicado + 1 = **7**. La cantidad de caminos de la base coincide con V(G); no se confunde con los nueve casos parametrizados.

## 9. Base de caminos y casos

Todos usan el test `EsValida_PrimerRequisitoIncumplido_DevuelveResultadoYMensajeEsperados` de [PasswordValidatorTests](../tests/MecaniCar360.Tests/PasswordValidatorTests.cs). Se comparan tanto bool como mensaje exacto.

| ID | Entrada ficticia / precondición | Camino | Resultado esperado |
|---|---|---|---|
| WB-01 | null; adicionales vacío y tres espacios | P1: 1-2-3-15 | false; «La contraseña es obligatoria.» |
| WB-02 | `Aa1!abc` (7 caracteres) | P2: 1-2-4-5-15 | false; «Debe tener al menos 8 caracteres.» |
| WB-03 | `aa1!abcd` (resto satisfecho) | P3: 1-2-4-6-7-15 | false; «Debe contener al menos una letra mayúscula.» |
| WB-04 | `AA1!ABCD` | P4: 1-2-4-6-8-9-15 | false; «Debe contener al menos una letra minúscula.» |
| WB-05 | `Aa!!abcd` | P5: 1-2-4-6-8-10-11-15 | false; «Debe contener al menos un número.» |
| WB-06 | `Aa12abcd` | P6: 1-2-4-6-8-10-12-13-15 | false; «Debe contener al menos un símbolo.» |
| WB-07 | `Aa1!abcd` (8 caracteres y todo satisfecho) | P7: 1-2-4-6-8-10-12-14-15 | true; error vacío |

P1 introduce la salida de N2; P2 agrega (2,4); P3 agrega (4,6); P4 agrega (6,8); P5 agrega (8,10); P6 agrega (10,12); P7 agrega (12,14). Cada camino agrega al menos una arista no recorrida por los anteriores. Las entradas satisfacen todas las decisiones previas al rechazo seleccionado; los siete caminos son técnicamente alcanzables y se automatizan como unit tests.

## 10. Trazabilidad y resultados

Los identificadores y entradas de las tablas anteriores individualizan los casos; los nombres completos de métodos enlazan cada técnica con su implementación.

| ID | Técnica | Funcionalidad | Test automatizado | Resultado obtenido |
|---|---|---|---|---|
| UT-01–UT-11 | Unit | DVH/DVV | Once métodos de SerializadorCanonicoTests, detallados arriba | PASS: obtenido coincide con lo esperado |
| BN-01–BN-03 | Equivalencia | Puntuación | Puntuacion_RepresentanteDeClase_ValidaSegunContrato, tres filas | PASS: obtenido coincide con lo esperado |
| BL-01–BL-06 | Límite | Puntuación | Puntuacion_ValorEnFrontera_ValidaSegunContrato, seis filas | PASS: obtenido coincide con lo esperado |
| WB-01–WB-07 | Camino básico | Política de contraseña | EsValida_PrimerRequisitoIncumplido_DevuelveResultadoYMensajeEsperados, nueve filas | PASS: obtenido coincide con lo esperado |
| EF-01 | Metadatos | Alineación EF | ModeloActual_ContraSnapshot_NoTieneCambiosPendientes | PASS: obtenido coincide con lo esperado |

El test EF-01 espera false de HasPendingModelChanges y conexión Closed. Usa una cadena ficticia local con puerto 1, no la configuración del usuario, y no abre conexión. No demuestra estado de migraciones aplicadas en ninguna base.

## 11. Defectos, correcciones y límites

La ejecución del 05/10/2026 terminó con 30 PASS, 0 FAIL y 0 SKIP en 3,7456 segundos reportados por VSTest (sin contar restore/build). Todos los bool, mensajes, tokens, hashes conocidos y relaciones esperadas de las tablas anteriores coincidieron con lo obtenido. No se encontraron defectos funcionales ni se hicieron correcciones productivas. El primer intento no llegó a ejecutar tests por MSB3027/MSB3021: la aplicación abierta bloqueaba su DLL. Se resolvió aislando artefactos, sin detenerla ni alterar código de negocio. La cobertura de los siete caminos se justifica por las entradas y el grafo; no se midió porcentaje de cobertura global ni se usó instrumentación de cobertura.

No se demuestra seguridad completa, matriz de permisos, persistencia SQL, transacciones, concurrencia, UI, validación de correo o Unicode exhaustivo de contraseñas. La suite prueba el contrato vigente, sin reformularlo. No requiere bases temporales ni limpieza de fixtures. No repite CORE ni las aceptaciones anteriores.

## 12. Ejecución reproducible

Desde la raíz:

```powershell
dotnet test MecaniCar360.sln -p:UseAppHost=false
dotnet build MecaniCar360.sln -p:UseAppHost=false
```

También se puede ejecutar simplemente `dotnet test` desde `tests/MecaniCar360.Tests`. La primera ejecución necesita restaurar paquetes NuGet. UseAppHost=false evita generar el ejecutable nativo, pero NO evita el bloqueo de la DLL de una aplicación abierta. Con la app en ejecución, usar la variante aislada indicada abajo; los tests no necesitan iniciarla. Sin parámetros de logger no se generan informes TRX ni archivos de resultados en el repositorio. bin/obj son artefactos normales ignorados por Git.

Los tests son independientes de SQL Server, de una sesión autenticada y de la disponibilidad de SMTP. La ejecución final registra total, PASS/FAIL/SKIP y duración a continuación.

Con la aplicación abierta, desde la raíz (comandos usados en esta validación):

```powershell
dotnet test MecaniCar360.sln --artifacts-path "$env:TEMP\MecaniCar360-Tests12" -p:UseAppHost=false --logger "console;verbosity=normal"
dotnet build MecaniCar360.sln --artifacts-path "$env:TEMP\MecaniCar360-Tests12" -p:UseAppHost=false
```

Resultado: 30 casos, 30 PASS, 0 FAIL, 0 SKIP. EF-01 PASS confirma HasPendingModelChanges=false sin conexión SQL. La duración indicada es una observación de esta ejecución, no un umbral de rendimiento.


## Calificación posterior a entrega e inicio en Agenda (cambio local sobre 2446b13)

La notificación de entrega utiliza SolicitudCalificacion = 8 + RecursoId (OT), independiente del título visible, para ofrecer el acceso a calificar la OT entregada. No se emite otra notificación. Su respuesta se deriva de la existencia de Calificacion, independientemente de Leida. Compatibilidad histórica de sólo lectura: OrdenPropia = 1 más el título antiguo exacto «Vehículo entregado» conserva el acceso. Ese tipo también identifica «Vehículo listo para retirar», por lo que no se interpreta cualquier OrdenPropia como solicitud. Las nuevas entregas sólo emiten el tipo 8; no se modifican filas históricas ni se renumeran los valores 1–7. Cambiar el título de una nueva solicitud no afecta su reconocimiento; una fila histórica sin identificador explícito sigue necesitando el título original. Otros avisos mantienen su destino anterior. TipoRecurso es una columna int nullable existente; no se agrega esquema.

CrearAsync exige CLIENTE activo y habilitado, sin perfil interno activo, propietario de la OT y titular actual del vehículo. Mantiene puntuación 1–5, comentario opcional de hasta 1000 caracteres y una calificación por OT. ADMIN conserva consulta, pero no creación. La UI utiliza radios con etiquetas y estrellas; el servidor revalida al guardar.

La transacción Serializable comienza antes de las lecturas decisivas. IntegridadTransactionInterceptor adquiere el mutex global al comenzar; luego se consultan proyecciones sin tracking de cuenta/orden/titularidad/calificación. SaveChanges y commit permanecen dentro de esa transacción y se conserva el índice único de OrdenTrabajoId. No se cambia EntregarAsync ni su política transaccional.

Pruebas no SQL: CalificacionEntregaTests ejecuta filtros y reglas reales en memoria, validaciones de entrada, proyección de solicitudes pendientes/respondidas y traducción SQL sin abrir conexión; complementa con inspección estructural de transacción, ownership y contrato MVC. InicioAgendaTests ejecuta el selector de destinos con permisos simulados. Estas pruebas **no ejecutan CrearAsync con persistencia exitosa**, la habilitación completa contra SQL, login HTTP ni carreras reales.

Pendiente con autorización separada y base SQL aislada:
1. Cliente habilitado propietario: entregar OT ficticia, comprobar un solo aviso, calificar desde él y consultar resultado. Marcar leído antes de responder no debe cambiar el estado de solicitud.
2. Rechazos sin inserciones: OT no entregada, otro cliente, titularidad finalizada, CLIENTE pendiente/inactivo, perfiles internos (incluido mixto CLIENTE+ADMIN), puntuación/comentario inválidos y duplicado.
3. Dos DbContext/conexiones independientes califican simultáneamente la misma OT: exactamente una fila; segundo intento rechazado, sin considerar timeout/deadlock como rechazo válido.
4. Fallo inyectado después del INSERT y antes del commit: un tercer contexto debe comprobar ausencia de calificación parcial y conservación de notificación, estado de OT e integridad DVH/DVV aplicable. Descartar el contexto fallido.
5. Cuenta/OT precargada antes de una modificación concurrente: comprobar que se rechaza con el estado vigente. Validar orden de bloqueo frente a entrega y otras escrituras.
6. Login ADMIN y CAJA estándar con TURNO_VER abre Turno/Agenda; MECANICO/STOCK/CLIENTE conservan destino. Dashboard sigue accesible con DASHBOARD_VER. Probar logo, Inicio, primer ingreso, denegación y permisos personalizados.

No usar MecaniCar360 ni TEST_CIERRE10_A123 para esta campaña. No se ejecutaron SQL, migraciones, seeds, navegador ni escenarios opt-in durante la implementación. En navegador quedan pendientes radios con flechas/Tab/Space, foco visible, lector de pantalla, anchos móviles y recorrido de notificación ajena. La campaña de 28 escenarios existente conserva su limitación B1.


## Formularios y mutaciones — revisión del 01/11/2026

Referencia inspeccionada: [clase 12 MDW 2026](https://dariomaranes.github.io/UAI-MDW-2026/clase-12/index.html). Base: `d38ec01` más los cambios locales de esta tarea. Esta sección registra implementación y límites; no certifica aceptación en navegador. La segunda pasada de cierre se detalla al final.

### Aplicación a MVC y alcance comprobado

Los controladores validan `ModelState`, los servicios devuelven `ServiceResult` y aplican permisos, ownership y reglas. Los formularios nativos conservan POST y antiforgery. El actor se obtiene de Claims, no de un campo editable. Tras éxito, las redirecciones producen un GET que consulta información nuevamente: no hacen falta Server Actions, AJAX ni invalidaciones de caché de Next.js. Esto no garantiza que una pestaña ya abierta o una página restaurada desde la caché del navegador muestre datos actuales; antes de una acción crítica debe revisarse el estado y el servicio debe revalidarlo.

Inventario de acciones POST de los módulos solicitados (los nombres corresponden a sus controladores; revisión estática, no ejecución funcional):

| Módulo / operaciones | Validación, rechazo y conservación | Éxito / actualización |
|---|---|---|
| Turno: Crear | `ModelState`, errores del servicio y reconstrucción de opciones; conserva ViewModel | Redirección existente |
| Turno: Cancelar, ClienteAusente, Reprogramar | Ausencia mantiene TempData. **Corregido:** cancelación/reprogramación recuperan entrada y errores en detalle autorizado; horarios se vuelven a consultar y sólo se reseleccionan si siguen disponibles | GET de detalle; estado revalidado en servicio |
| Turno: CrearPropio, CancelarPropio | Contratos HTTP auxiliares, no confundirlos con los formularios HTML del portal | Respuestas HTTP existentes; sin conversión a MVC HTML |
| Vehiculo: Crear, Editar, CambiarEstado | Alta/edición conservan modelo y catálogos; estado usa mensaje general | PRG existente |
| IngresoVehiculo: Registrar | Conserva ViewModel y recarga información de pantalla; servicio revalida turno | PRG existente; no se modifica la atomicidad de ingreso/OT |
| OrdenTrabajo: AsignarMecanico, TomarOrden, IniciarReparacion, Finalizar, Entregar, ActualizarObservaciones, ActualizarCostoDiagnostico | **Corregido:** Finalizar, ActualizarObservaciones y ActualizarCostoDiagnostico conservan entrada/errores y no invocan escritura con binding inválido; reconstruyen detalle autorizado. Las otras transiciones conservan mensajes/redirección | GET de detalle; ADMIN asigna, MECANICO toma; no se amplían permisos |
| Diagnostico: Iniciar, Guardar | Corregido en segunda pasada: Guardar conserva descripción/ModelState y reutiliza un parcial con controles de acceso y estado | GET de OT tras éxito; error reconstruye formulario desde consulta autorizada de OT |
| Presupuesto: Crear, AgregarItem, EliminarItem, EnviarAprobacion, Aprobar, Rechazar | Corregido en segunda pasada: recupera formulario autorizado, entrada y evidencias; ErrorOperacion es fallback si falta contexto o cambia el recurso/versión | PRG a Detalle/Propio; decide sólo propietario habilitado; versiones no se sustituyen al reintentar |
| Stock: Crear, Editar, CambiarEstado | Alta/edición ya conservan modelo y opciones; cambio de estado no requiere borrador | PRG existente |
| Stock: RegistrarIngreso, RegistrarSalida, RegistrarAjuste | **Corregido:** error de binding junto al campo y resumen; rechazo de servicio general; vuelve al detalle autorizado con ModelState, datos y opciones actuales. Se distingue el formulario rechazado para no copiar cantidad/observaciones a otro | PRG sólo tras éxito; sin cambio del servicio ni de lotes |
| Stock: AgregarProveedor, CambiarProveedorPrincipal, ActualizarPrecio, EliminarProveedor | Corregido en segunda pasada: asociación/precio conservan entrada y opciones; sólo la fila rechazada se abre y recupera su precio | GET de asociaciones |
| Proveedor: Crear, Editar, CambiarEstado | Alta/edición conservan modelo y mensajes; estado sin datos adicionales | PRG existente |
| Factura: Emitir, RegistrarPago | Pago conserva ViewModel y recarga factura; **conserva SaldoEsperado original**, no permite convertir un reintento en un cobro nuevo | PRG existente; no se altera control de saldo ni transacción |
| Garantia: Crear, Anular | **Corregido Crear:** binding y negocio vuelven a la vista, recuperan selección y valores desde ModelState y reconstruyen ítems autorizados. Anulación mantiene su mensaje | PRG tras éxito; si ya no es elegible, no se ofrecen ítems obsoletos |
| Calificacion: Crear | **Corregido:** ya no devuelve JSON de ModelState al formulario HTML; conserva modelo, separa error general y errores de campos. Reconsulta acceso/elegibilidad y oculta formulario si dejó de corresponder | PRG tras éxito; una calificación existente no se convierte en otra escritura |
| Usuario: NuevoPersonal, Crear, Editar, CambiarEstado | Alta/edición ya devuelven modelo y reconstruyen opciones donde corresponde; no se almacenan credenciales en el navegador | PRG existente |
| PortalCliente: MisDatos, NuevoVehiculo, NuevoTurno, CancelarTurno | Formularios principales conservan ViewModel/opciones; cancelación conserva contrato existente | PRG y consultas propias; ownership sigue en servidor |

El inventario no convierte el atributo de un controlador en prueba de autorización completa. Los tests de permisos, ownership, concurrencia y modelos existentes siguen vigentes; falta comprobar los resultados persistidos en un entorno autorizado.

### Componente compartido

`wwwroot/js/forms.js`, cargado al final de `_Layout`, añade feedback a POST nativos del mismo origen y ventana. Respeta confirmaciones canceladas, validación HTML/unobtrusive y handlers que cancelan el envío. Excluye GET, destinos externos/otras ventanas, `data-ajax="true"` y `data-mc-submit="false"`. No intercepta ni reemplaza la escritura con fetch. No toca las vistas `Layout = null`.

- Publica «Procesando…» con `role=status` y `aria-busy`; bloquea un segundo submit por clic o Enter. Deshabilita los submitters después de su serialización para conservar nombre/valor. No deshabilita campos ni antiforgery.
- Al volver con `pageshow`, o si un handler cancela el envío, restaura sólo los botones que habilitó el componente y el estado previo de `aria-busy`.
- «Recuperar formulario» permite recuperar una navegación interrumpida, previa advertencia de resultado incierto. **No reenvía**. Antes de repetir, comprobar si se guardó: ni un timeout ni una red interrumpida prueban rollback. No se desbloquea por temporizador ni se reintenta automáticamente.
- Asocia mensajes MVC `data-valmsg-for` a controles del mismo formulario con IDs únicos y `aria-describedby`, conservando ayudas existentes. Actualiza `aria-invalid` al cambiar el mensaje. No inventa etiquetas ni cambia validaciones. Esta mejora requiere JS; no certifica toda la accesibilidad sin JS.
- No guarda borradores, secretos ni valores en localStorage, sessionStorage o cookies. El servidor conserva únicamente la entrada en la respuesta al rechazo; las opciones retiradas/inaccesibles no se reintroducen.

### Doble envío: límites de servidor y trabajo detenido

El feedback no es idempotencia. Se inspeccionaron las protecciones existentes: transacciones de turnos/recepción/toma de OT, decisión de versiones de presupuesto, unicidad de factura/garantía/calificación y validación de saldo esperado en pagos. No se modificaron ni se probaron carreras SQL.

**Antecedente de clase 12 (superado por SEC-05 abajo):** `StockService.Lotes.RegistrarIngresoAsync`, `RegistrarSalidaAsync` y los ajustes manuales validan y serializan operaciones, pero dos POST válidos sucesivos pueden representar dos movimientos. No se agregó una clave de idempotencia ni se cambió la regla de negocio. Para comprobarlo: en base aislada, repetir la misma operación y comparar movimientos/lotes/saldo/auditoría; distinguir dos movimientos intencionales de un reintento requiere acordar el contrato antes de modificar persistencia.

**Actualización:** se corrigieron las brechas de diagnóstico, presupuesto y asociaciones señaladas en la primera pasada. No se restauran acciones cuando se perdió acceso o elegibilidad, ni se sustituye una versión obsoleta. Ver detalles de la segunda pasada al final.

Tampoco se clasificaron mensajes de `ServiceResult` comparando texto: hay validaciones de entrada dentro de servicios que devuelven un mensaje general sin clave de campo. Incorporar errores tipados afectaría contratos; se conserva el mensaje general y no se duplica la regla en JavaScript.

### Evidencia automatizada y pendientes

Ejecutado en la primera pasada (histórico):

```powershell
dotnet build MecaniCar360.csproj --configuration CierreB -p:UseAppHost=false -v:q
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration CierreB -p:UseAppHost=false --filter 'FullyQualifiedName!~OnboardingSqlIntegrationTests&FullyQualifiedName!~ControlHistorialMigracionesSqlTests&FullyQualifiedName!~PermisosIndividualesSqlTests&FullyQualifiedName!~SeguridadCatalogoSqlTests' -v:q
node --test tests/browser/forms.test.cjs
git diff --check
```

`FormulariosMutacionesTests` agrega doce casos: rechazos reales de controlador/servicio con un doble ADO.NET en memoria que no permite escrituras ni transacciones; conservación de ModelState/selección; denegación de acceso al reconstruir formularios; más una comprobación estructural de contratos Razor. No prueba creación exitosa ni renderizado HTML completo. `tests/browser/forms.test.cjs` ejecuta el JS con un DOM doble usando únicamente Node y su runner incorporado: doble submit, controles inicialmente deshabilitados, cancelaciones, recuperación, exclusiones y asociación dinámica de errores. **No es una prueba de navegador**. Node es sólo necesario para esa comprobación, no para ejecutar MVC.

Build: 0 errores y 26 CS8618 conocidas. Suite .NET de la primera pasada: 349 aprobadas, 0 fallidas, integración SQL opt-in excluida. JavaScript: 14 aprobadas con DOM doble. Diff sin errores de whitespace, incluidos archivos nuevos. No se inició la aplicación ni se ejecutó SQL, SMTP, OAuth, migraciones o seeds.

Pendientes de navegador y dispositivo real, complementando la matriz de CONVENCIONES-VISUALES:

1. En cada formulario cambiado, provocar un error de formato y un rechazo de negocio; verificar campo/resumen, valores, selección y permiso vigente. Corregir y guardar una sola vez; comprobar GET y datos persistidos sólo con autorización SQL.
2. Probar 320, 375, 768 y 1366 px, zoom 200 %, Tab/Enter, lector de pantalla y radios de calificación. Mensajes, recuperación y botones alcanzables; sin desbordamiento ni foco invisible.
3. En teléfono real: teclado abierto, botón alcanzable, campos sin zoom inesperado, toque y doble toque, red lenta, cancelación de navegación y regreso con Back. Comprobar el estado antes de cualquier reintento tras interrupción.
4. Verificar que un botón con nombre/valor siga enviándolo, que las confirmaciones canceladas no bloqueen y que un campo inválido no inicie el estado pendiente.
5. Comprobar menú Mi cuenta, logout y formularios con scripts propios; las páginas independientes de activación/restablecimiento deben conservar aislamiento.

Todas estas comprobaciones están **NO EJECUTADAS**. No se declara aceptación integral ni equivalencia entre las pruebas en memoria y concurrencia SQL.


### Segunda pasada — cierre de brechas de formularios (01/11/2026)

- **Diagnóstico:** `Guardar` conserva descripción/ModelState, consulta `OrdenTrabajoService.ObtenerPorIdAsync` (permiso y alcance) y presenta `Views/Diagnostico/Guardar.cshtml`. El formulario se extrajo a `_Formulario.cshtml` y se reutiliza desde OT: mismos campos, POST, antiforgery, asignación y estados. Error de campo junto a descripción; negocio en resumen. `Iniciar` sólo envía ID. No hay otro editor ni selector HTML de evidencias de diagnóstico: no se inventó uno.
- **Presupuesto:** cada alta de ítem es un POST; no hay grilla editable dinámica. Se recuperan descripción/cantidad/precio/repuesto, evidencias al enviar y motivo al rechazar. Eliminar/aprobar no tienen más entrada editable. Crear sólo recibe OT y mantiene error general. Tras éxito se conserva PRG.
- **Contexto de pantalla:** se añadió `ordenTrabajoId` opcional a los POST de presupuesto y sus formularios, exclusivamente para reconstrucción. No se pasa a las mutaciones. `MostrarRechazo` utiliza consultas autorizadas existentes; `PresentarRechazo` verifica ID de presupuesto/versión. Una versión cambiada no se reemplaza silenciosamente para decidir otra. Formularios antiguos sin ese contexto mantienen el fallback seguro y deben abrirse nuevamente. No cambiaron contratos de servicios ni consultas EF.
- **Asociaciones comerciales:** `AgregarProveedor` rechaza binding inválido antes de negocio y reconstruye opciones autorizadas. `ActualizarPrecio` consulta la relación autorizada y recupera precio/error sólo en su fila, abriendo el panel. No contamina otras filas ni el formulario de alta. Principal/eliminar sólo envían ID y conservan PRG/mensajes.
- **ViewModel:** Repuesto/Proveedores/ProveedoresDisponibles son datos de presentación con `BindNever`/`ValidateNever`, cargados en servidor. Así no se rechaza un alta válida por no enviar el objeto Repuesto completo. No es un cambio del modelo persistido.
- **Opciones retiradas:** no se reintroducen proveedores/repuestos/evidencias fuera del catálogo autorizado. El selector de proveedor tiene opción vacía; un repuesto retirado genera error de selección, evitando convertir silenciosamente el ítem en uno sin repuesto. Si desaparece elegibilidad o acceso, no se ofrece una acción indebida.

Errores de binding por campo; `ServiceResult` permanece general cuando no proporciona clave de campo. No se interpretaron textos ni se duplicaron reglas. No se afirma que todos los servicios tengan errores tipados: cambiar ese contrato queda fuera del alcance.

**Movimientos manuales: recomendación de idempotencia, no implementación**

`StockService.Lotes.EjecutarStockAsync` posee transacción Serializable, commit/rollback y limpieza del tracker tras rechazo. La protección global DVH/DVV precede a los bloqueos de OT/inventario/lotes. Mantiene coherencia por operación, pero no identifica la intención del usuario. Un mismo ingreso válido reenviado puede generar otro movimiento; una salida puede repetirse si queda saldo, y un ajuste si siguen cumpliéndose sus restricciones. Dos pestañas, reintento tras perder la respuesta o POST directo son escenarios relevantes. Es un riesgo derivado del código, no un duplicado observado mediante SQL aquí.

| Alternativa | Evaluación |
|---|---|
| Bloqueo JS o caché por proceso/sesión | No coordina commit ni sobrevive reinicios/otras instancias; sólo UX |
| Comparar contenido y ventana temporal | Confunde reintento con dos movimientos legítimos idénticos; no recomendable |
| Clave persistida por actor/operación, única, con huella de entrada y resultado | Alternativa robusta recomendada para una tarea separada autorizada |

La opción recomendada genera una clave por intención y la reutiliza al reintentar; misma clave/otra entrada se rechaza. Registro de clave y movimiento deben confirmarse atómicamente, respetando el orden de bloqueos e integridad. Revalidar autorización también al devolver un resultado anterior. Requiere diseñar contrato, almacenamiento/índice único, caducidad y migración: no se implementa aquí. No reutilizar observaciones ni auditoría como almacén improvisado.

Pruebas futuras autorizadas: dos conexiones con misma clave dejan un movimiento; otra entrada con igual clave se rechaza; claves distintas permiten movimientos intencionales idénticos; rollback permite reintentar sin parcial; respuesta perdida recupera resultado confirmado; otro actor no obtiene resultados ajenos. Verificar lotes/saldo/auditoría/DVH/DVV. No se ejecutó esa campaña.

**Resultados de segunda pasada:** build con 0 errores y las 26 CS8618 conocidas; suite .NET no SQL con **365 aprobadas, 0 fallidas** (16 casos nuevos sobre las 349 iniciales); JavaScript con **14 aprobadas**; `git diff --check` sin errores, también comprobados los archivos nuevos. Sin SQL, migraciones, seeds ni inicio de aplicación. Pruebas nuevas en `FormulariosMutacionesTests`: binding inválido sin escritura, consulta denegada al reconstruir, conservación de ModelState, identidad de recurso/versión y selección retirada; más comprobaciones estructurales de Razor/metadatos. Los dobles ADO.NET no abren conexiones reales y fallan ante cualquier intento de escritura/transacción. No prueban persistencia exitosa ni renderizado completo en navegador.

Aceptación pendiente: provocar error de campo y negocio en diagnóstico, ítem/repuesto, evidencias, rechazo, asociación y precio en dos filas. Confirmar valores, fila abierta, opciones, permiso revocado, versión cambiada, selección retirada, mensajes y posterior PRG. Probar anchos/teclado/dispositivo según la matriz anterior. No se declara cerrada integralmente la clase 12: falta evidencia funcional y queda documentada la idempotencia, cuyo cambio de persistencia está fuera de esta tarea.


## SEC-05 ? Idempotencia de movimientos manuales (03/11/2026)

**Actualización 04/11/2026:** los 12 escenarios de idempotencia de la tercera campaña están aprobados; ver [cierre SQL](#cierre-sql-sec-01020508--04112026). Los resultados y pendientes siguientes conservan el estado histórico del 03/11; no implican que los escenarios ahora acreditados sigan sin ejecutar.

Implementaci?n en `StockService.Idempotencia.cs`, `StockService.Lotes.cs`, `StockController` y `Stock/Detalle`: cada formulario tiene una clave GUID; los rechazos conservan la clave enviada y una nueva carga tras ?xito genera claves nuevas. La clave no sustituye permisos ni antiforgery. Clave ausente/inv?lida se rechaza, no se reemplaza en el POST. Dos formularios nuevos con claves distintas representan operaciones distintas aunque sus datos coincidan.

`OperacionesStockIdempotentes` registra s?lo resultados exitosos, asociados al usuario, operaci?n, huella SHA-256 determinista de los par?metros efectivos y movimiento ?nico. La consulta protegida de clave ocurre dentro de `EjecutarStockAsync`, despu?s del bloqueo global de integridad y antes de OT/inventario. Un reintento coincidente devuelve el mensaje original sin repetir movimiento, lote, auditor?a o notificaci?n; otra identidad/operaci?n/huella se rechaza. Se revalida permiso vigente incluso para recuperar resultados. Un rollback elimina conjuntamente el movimiento y el registro t?cnico; no se almacena un estado pendiente ni se borran claves autom?ticamente. No se modific? el consumo incremental de presupuestos.

Registro histórico: la tabla técnica de idempotencia de movimientos de stock (clave, índice único de movimiento, índice de usuario y FKs sin cascada) forma hoy parte del esquema de la migración consolidada.

La tabla t?cnica queda fuera de DVH/DVV conforme a la cobertura explícita de tablas descrita en `integridad-dvh-dvv.md`. No se cambia el registro ni la l?nea base. Movimientos, lotes, repuestos y auditor?as conservan su protecci?n transaccional. Una alteraci?n directa de la nueva tabla no se detecta mediante DVH/DVV; la huella de solicitud no es un verificador de integridad de dicha tabla.

Pruebas sin SQL: `StockIdempotenciaTests` ejercita huellas (culturas, importes, par?metros y null), comparaci?n de actor/operaci?n/solicitud, rechazo de clave vac?a antes de transacci?n, conservaci?n y renovaci?n de claves de formulario y metadatos de modelo/migraci?n. No simulan una demostraci?n de bloqueo ni de rollback SQL.

Pendiente en SQL aislado autorizado: repetici?n secuencial y simult?nea de ingreso/salida/ajuste; una sola fila de movimiento, saldo/FIFO/lote correcto y ausencia de auditor?as/avisos duplicados; rollback antes de commit y reintento; respuesta perdida/reinicio; revocaci?n de permiso; dos claves con datos iguales; integridad antes/despu?s y regresi?n de aprobaci?n incremental. Pendiente navegador: doble clic/reenv?o, conservaci?n de clave tras errores y PRG. SEC-05 no tiene todav?a validaci?n transaccional real.

Validaci?n ejecutada SEC-05: build CierreB sin errores (26 advertencias CS8618 preexistentes al recompilar; build incremental final sin advertencias). Suite .NET no SQL: **414 aprobadas, 0 fallidas, 0 omitidas**, excluyendo `OnboardingSqlIntegrationTests` y con opt-in deshabilitado. Incluye 19 casos nuevos de `StockIdempotenciaTests`. `git diff --check` sin errores. No se ejecutaron SQL, migraciones, seeds ni navegador.


## SEC-07 ? Dependencias NuGet (03/11/2026)

Se mantiene `net8.0`, los cuatro paquetes EF Core `8.0.2`, SqlClient `5.1.4`, BCrypt `4.0.3` y PDFsharp `6.2.4`. No se modificaron servicios, modelo ni migraciones. Se agregaron seis referencias expl?citas en el proyecto principal para elevar exclusivamente las ra?ces transitivas necesarias; los proyectos dependientes las reciben por ProjectReference.

| Paquete/grupo | Resuelto anterior | Resuelto nuevo | Motivo |
|---|---|---|---|
| Azure.Identity | 1.10.3 | 1.17.1 | Primera versi?n estable no marcada obsoleta encontrada en los metadatos consultados; corrige los avisos Azure |
| Azure.Core | 1.35.0 | 1.50.0 | Dependencia de Azure.Identity |
| Microsoft.Identity.Client / Extensions.Msal | 4.56.0 | 4.78.0 | Se elevan por Azure.Identity, sin referencias directas redundantes |
| IdentityModel.Protocols.OpenIdConnect / Protocols / JsonWebTokens / Tokens / Logging y System.IdentityModel.Tokens.Jwt | 6.24.0 | 7.7.3 | Una referencia a OpenIdConnect eleva la cadena; evita la rama 6 marcada obsoleta |
| Microsoft.IdentityModel.Abstractions | Transitiva anterior de IdentityModel | 8.14.0 | M?nimo requerido por MSAL actualizado, aceptado por los rangos del resto de IdentityModel |
| Microsoft.Extensions.Caching.Memory | 8.0.0 | 8.0.1 | Correcci?n de DoS |
| System.Formats.Asn1 | 5.0.0 | 8.0.1 | Correcci?n de DoS en certificados |
| System.Security.Cryptography.Pkcs | 8.0.1 | 8.0.2 | Correcciones de DoS en CMS |
| System.Text.Json (aplicaci?n) | 8.0.0 | 8.0.5 | Correcciones de DoS; la referencia sigue siendo necesaria tras elevar Azure/IdentityModel |

La selecci?n se contrast? con los metadatos p?blicos de NuGet (deprecaciones y rangos de dependencia). IdentityModel cambia de versi?n mayor de biblioteca, no de framework: no se modific? la configuraci?n de autenticaci?n. La compatibilidad observada es compilaci?n y pruebas no SQL; las conexiones SQL y los flujos externos reales no fueron ejecutados.

Validaciones ejecutadas:

- Restore con `NuGetAuditMode=all`: aplicaci?n, suite principal, ConcurrencyTests, ConcurrencySetup y herramienta Integridad; sin NU1605, NU1608 ni advertencias de vulnerabilidad en los assets finales.
- `dotnet list ... package --vulnerable --include-transitive --format json` sobre la soluci?n y los tres proyectos auxiliares: ning?n paquete vulnerable informado por las fuentes consultadas.
- Build CierreB de aplicaci?n y los tres auxiliares: sin errores. La compilaci?n de la aplicaci?n conserva 26 CS8618 preexistentes; auxiliares sin advertencias.
- Suite principal excluyendo OnboardingSqlIntegrationTests y opt-in deshabilitado: **415 aprobadas, 0 fallidas, 0 omitidas**. Incluye modelo/snapshot y regresiones SEC-01/02/03/04/05.
- `Huella_ConservaContratoJsonVersionUno`: aprobada antes y despu?s de actualizar; compara la huella con JSON fijo que incluye Unicode escapado, decimal, orden de propiedades y null. No se cambi? la implementaci?n de SEC-05.
- JavaScript (`forms.test.cjs`, `navigation.test.cjs`): **20 aprobadas, 0 fallidas**.
- `git diff --check`: sin errores.

Aviso no relacionado con vulnerabilidades: `dotnet list ... --deprecated --include-transitive` informa System.Collections.Immutable 6.0.0, dependencia preexistente de Microsoft.CodeAnalysis.Common 4.5.0 / System.Reflection.Metadata 6.0.1 en las herramientas de dise?o EF. Se conserva para no ampliar SEC-07 a una actualizaci?n de tooling; no fue introducida por las seis referencias nuevas. No se suprimieron avisos ni se alter? NuGet.Config.

No se ejecut? la aplicaci?n, SQL, seeds, migraciones, herramientas operativas ni la campa?a de concurrencia. Siguen pendientes SQL aislado (transacciones/bloqueos/interceptores), OAuth real y comprobaci?n visual de PDF. La ausencia de avisos NuGet corresponde al cat?logo consultado, no garantiza ausencia absoluta de vulnerabilidades.


## SEC-08 ? Reenv?os de credenciales e invitaciones (03/11/2026)

**Actualización 04/11/2026:** los ocho escenarios de correos de cuenta de la tercera campaña están aprobados con transporte simulado; ver [cierre SQL](#cierre-sql-sec-01020508--04112026). Los resultados y pendientes siguientes describen la implementación del 03/11; conservar los pendientes no cubiertos.

`EmisionCorreoCuenta.ConfigurarLimiteHttp` registra `CorreosCuentaPorIp`: ventana fija de un minuto, cinco solicitudes por IP normalizada, sin cola. Se comparte entre POST Recuperar/SolicitarEnlace de SeguridadCliente, Index de RegistroCliente y Emitir de InvitacionCliente. Es independiente de LoginPorIp; las acciones de validaci?n/consumo conservan su pol?tica previa. Reutiliza el manejo 429/Retry-After de Program. No se conf?a en X-Forwarded-For ni se modific? la configuraci?n de proxies. La ventana fija puede admitir r?fagas a ambos lados de un l?mite de ventana; no equivale a cinco solicitudes en cualquier intervalo m?vil de 60 segundos.

`SeguridadClienteService.EmitirEnlaceAsync` comprueba 60 segundos desde EnlacesPasswordCliente.FechaCreacion dentro de Serializable, despu?s del bloqueo de Persona y Reload del enlace. Recuperaci?n y solicitud autenticada comparten esa fila. Una solicitud suprimida retorna antes de generar token/hash, reemplazar la fila o llamar a SMTP; mantiene la respuesta p?blica neutra. InvitacionClienteService aplica el mismo intervalo sobre la m?xima FechaCreacion de las invitaciones de la Persona bajo el bloqueo existente, antes de generar token o invalidar invitaciones. No se filtraron los intentos fallidos/consumidos/invalidados: SMTP fallido tambi?n consume el intervalo, que vence sin intervenci?n a los 60 segundos. Se conserva la invalidaci?n espec?fica del token afectado por un fallo SMTP.

Orientaci?n: reserva at?mica por UsuarioId antes del env?o, en una instancia local al proceso de LimiteOrientacionCorreo. Incluye fallos de transporte, permite otro intento a los 60 segundos y limita la memoria a 10000 identidades; al llenarse s?lo libera reservas vencidas, sin expulsar restricciones vigentes. No almacena correos ni tokens. **Limitaciones:** se reinicia con el proceso, no coordina instancias y no comparte cupo con los enlaces de contrase?a. La pol?tica HTTP tambi?n tiene contadores locales. No constituye una defensa global contra m?ltiples IP/procesos ni elimina el posible canal temporal por espera SMTP.

No se agregaron tablas, migraciones, dependencias ni campos. DVH/DVV y EmailService permanecen intactos. El resultado p?blico no distingue supresi?n, inexistencia o env?o. La pantalla interna autorizada de invitaci?n puede informar que debe esperar; no afirma que se haya enviado otro correo.

Validaci?n ejecutada: build CierreB sin errores (26 CS8618 preexistentes en recompilaci?n; incremental final sin advertencias). **431 pruebas .NET no SQL aprobadas, 0 fallidas, 0 omitidas**; incluye 16 casos nuevos en EmisionCorreoCuentaTests. **20 pruebas JavaScript aprobadas, 0 fallidas**. `git diff --check` sin errores.

Alcance de la evidencia: host HTTP m?nimo con pol?tica de producci?n, antiforgery real, cupo compartido, IPv4/mapeada IPv6, otra IP, 429/Retry-After y pol?tica de login independiente. Metadatos de los cuatro POST verifican pol?tica y antiforgery. Reglas temporales ejercitadas con fechas controladas; reserva de orientaci?n bajo llamadas paralelas y capacidad completa; env?o de orientaci?n mediante override de EmailService.EnviarMensajeAsync sin SMTP, incluyendo excepci?n. Respuesta neutra del controlador comprobada con entrada no elegible. El orden bloqueo/recarga/espera/generaci?n/invalidaci?n se verifica estructuralmente; **no es una prueba de conservaci?n persistida ni de carreras SQL**.

Pendiente SQL aislado autorizado: emitir, repetir desde recuperaci?n y sesi?n autenticada, comprobar que hash/fechas/estado no cambian y que no se env?a durante el intervalo; reemisi?n admitida al vencer; concurrencia de solicitudes; fallo SMTP y reintento; invitaciones p?blicas/internas y reinicio. Los escenarios SQL anteriores que reemiten inmediatamente deben considerar ahora el intervalo expl?cito antes de esperar un token nuevo, sin desactivar el control. Pendiente navegador: mensajes, antiforgery, recuperaci?n despu?s de 429 y comportamiento con IP real detr?s del proxy. No se ejecutaron SQL, migraciones, seeds, correos reales ni la aplicaci?n de aceptaci?n.

## Cierre SQL SEC-01/02/05/08 — 04/11/2026

Campaña `b6693ea9b36f469eb13d130aee029d56`: **24 ejecutadas, 24 aprobadas, 0 fallidas, 0 omitidas**. Distribución: SEC-01 (2), SEC-02 (2), SEC-05 (12), SEC-08 (8). Duración medida en TRX: **49,822 segundos**; código de salida **0 informado por el operador**. Se revisaron 24 resultados y definiciones únicos, sin errores, timeouts ni abortos. No se repitieron pruebas durante este cierre documental.

El [registro del harness](../tests/MecaniCar360.ConcurrencyTests/README.md#cierre-de-la-tercera-campaña--04112026) contiene el inventario de casos, la ruta exacta del TRX, SHA-256 `41107FBF1AD4A1C7F5C50F87D89982EC9BC68E7168254F95D03DD340902FE80C`, trazabilidad del paquete y antecedentes. Primera campaña: fallo de vigencia de invitaciones; segunda: 6 PASS/18 FAIL por SnapshotAsync; tercera: 24 PASS tras corregir exclusivamente el harness. Se conservan los resultados históricos.

Cobertura SQL ahora acreditada:

- SEC-01: inicio de diagnóstico concurrente y rechazo desde entidad precargada obsoleta.
- SEC-02: iniciar reparación/finalizar sin repetir transición desde un contexto precargado.
- SEC-05: ingreso, salida, ajustes positivo/negativo; primera ejecución, reintento idéntico, conflicto de parámetros, misma clave concurrente y rollback precommit con reintento. Aserciones de saldos, lotes/FIFO, idempotencia, auditoría/notificaciones e integridad según cada caso.
- SEC-08: supresión y conservación de enlaces, consumo, reemisión, concurrencia y fallos simulados de transporte, invitaciones y respuesta neutra; persistencia comprobada con contextos independientes.

Pendientes no convertidos en PASS: reinicio/respuesta perdida real, revocación de permisos durante el circuito, dos claves intencionales distintas con contenido igual y regresión de aprobación incremental de presupuestos; aceptación de formularios/PRG, navegador y SMTP real. No se certifica OAuth ni el pipeline HTTP mediante acciones MVC directas. Los contadores en memoria y el transporte simulado conservan sus límites.

**No cierra D3/AC14 ni los 28 escenarios originales. B1 permanece:** sin observación directa de espera por bloqueos SQL ni garantía universal frente a deadlocks. Tampoco constituye aceptación integral de los 65 CU. Se inspeccionaron TRX, 56 manifiestos y hashes del paquete de la tercera campaña; no se verificaron backups ni toda la evidencia de la primera campaña. No se consultaron bases ni claims en esta revisión.

## Cierre SQL ADMINACT — 10/11/2026

Campaña `ebb89c23f9114c978d3e6b6030c6cd72`: **11 ejecutadas, 11 aprobadas,
0 fallidas, 0 omitidas; salida 0**. Alcance, casos, SHA-256 del TRX y conservación
de evidencias en el [cierre ADMINACT del harness](../tests/MecaniCar360.ConcurrencyTests/README.md#cierre-adminact-20261110).
Reutiliza el esquema existente; no agrega migraciones.

Pendientes: emisión/reemisión local privilegiada, rollback del bootstrap inicial,
preservación de administradores por el seed, SMTP real y navegador.
B1 permanece abierta (sin observación directa de espera por bloqueos SQL).
Se conserva el cierre SEC anterior; este resultado no cierra D3/AC14, los 28
escenarios originales ni la aceptación integral.

## Rediseño de turnos: cupos de recepción (pendiente de aceptación SQL)

`CuposRecepcionTests` verifica reglas de conteo, límites temporales, exclusión de ingresos,
autorización, traducción relacional sin conexión, coincidencia modelo/snapshot y carácter
aditivo de la configuración de cupos. Se mantienen las pruebas
previas. Las comprobaciones estructurales no acreditan por sí solas exclusión mutua SQL.

Se agregaron ocho variantes SQL en `SqlConcurrencyTests.CuposRecepcion.cs` utilizando el
harness existente, **sin ejecutarlas**. Detalle y filtro en el
[README del harness](../tests/MecaniCar360.ConcurrencyTests/README.md#cupos-de-recepción-casos-pendientes).
Requieren una base aislada nueva con la migración consolidada y autorización independiente;
no reutilizar bases ni claims de campañas cerradas. Los cierres SEC y ADMINACT anteriores
no acreditan este rediseño. B1 y la aceptación manual permanecen pendientes.

La prueba manual debe seguir las precauciones de la
[operación local](OPERACION-LOCAL-1.0.md#recepción-con-cupos-diarios-y-ausencias-automáticas),
en particular la persistencia automática de ausencias y el requisito de migración previa.

El ajuste final agrega `HorariosRecepcionTests`: grilla de doce horarios, márgenes
configurables, rechazo de horas inválidas desde el servicio sin conexión SQL, cupos
restantes diarios/horarios y conservación de la representación histórica. El cupo
inicial de la migración pendiente se ajusta de 40 a 24, sin otra migración ni cambio
de esquema. La suite existente sigue verificando ausencias y exclusión de recepciones.


## Catálogos ADMIN y excepciones de vehículo — validación pendiente de aplicación

Registro histórico de la migración que introdujo las excepciones de vehículo y compatibilidad de repuestos (hoy incorporada al esquema consolidado; el script por migración ya no existe, ver tag `respaldo/pre-consolidacion-migraciones`).

Antes de generarla se ejecutó la comparación modelo/snapshot existente (PASS) y una comparación de operaciones que permitió sólo dos FK nullable en Vehiculos, dos columnas manuales, el CHECK de combinaciones y la tabla/índice de compatibilidad. No hay seed, cargas, reinterpretación de textos ni cambios a la cobertura DVH/DVV. El Up conserva los IDs existentes, agrega campos nullable y la tabla vacía. El Down está bloqueado si existen compatibilidades o referencias manuales: no sustituye NULL por IDs ficticios ni borra información de esta funcionalidad. Un rollback posterior al uso requiere un procedimiento de preservación aprobado.

Pruebas no SQL: `CatalogosExcepcionesTests` (combinaciones, validación del servicio con transporte vacío, metadatos FK/PK, consulta traducible, auditoría real preparada en el contexto y rechazo de actor distinto, permisos, operaciones de migración y conservación de conceptos manuales/mixtos); `CatalogosRazorTests` (formularios reales de alta/edición/portal, prefijos de binding, codificación HTML y presentación/snapshot); `tests/browser/catalogos.test.cjs` (JavaScript en DOM simulado, dependencias, alternativa manual y búsqueda). Se conserva y adapta `StockPresupuestoRegresionTests` a la consulta de compatibilidad. Las comprobaciones estructurales de transacción/stock/factura no son ejecución SQL de esos circuitos.

Pendiente SQL aislado, con autorización separada: aplicar Up sobre una copia controlada y comparar filas históricas; comprobar CHECK/FK/PK con entradas inválidas; altas concurrentes de la misma compatibilidad; retiro/repetición; fallo antes del commit y auditoría sin cambios parciales; verificar DVH/DVV vigente sin recalcularlo; presupuesto manual/mixto, aprobación FIFO y factura desde snapshot. No se ejecutan campañas anteriores como sustituto.

Aceptación manual después de revisar/aplicar la migración y autorizar arranque:

1. ADMIN mantiene marcas, modelos y fichas de repuestos; CAJA/STOCK/MECANICO no acceden a esas mutaciones por GET ni POST. STOCK conserva movimientos, lotes y administración de proveedores; CAJA conserva vehículos/recepción.
2. En alta/edición interna y alta propia CLIENTE, recorrer catálogo completo, marca de catálogo + otro modelo, y otra marca + otro modelo. Comprobar persistencia, mensajes y que los catálogos no aumentan automáticamente; rechazar mezclas contradictorias.
3. Consultar vehículo en ficha operativa, portal, turno y recepción; registrar un ingreso autorizado y verificar su descripción snapshot. Revisar órdenes y garantía cuando corresponda al circuito autorizado.
4. ADMIN abre Stock/Detalle → Compatibilidades, agrega/retira un modelo y verifica auditoría. Sin datos preparados no registrar PASS.
5. En presupuesto de OT autorizada, buscar por SKU/nombre dentro de compatibles; sin coincidencias o con modelo manual, agregar uno o más conceptos manuales y continuar. Los conceptos sin RepuestoId no mueven inventario. Probar mezcla y conservación de importes/descripciones de la versión aprobada y su factura tras cambiar el catálogo.
6. Revisar teclado, móvil y mensajes; no afirmar aceptación por el renderizado automatizado. No modificar datos existentes ni aplicar la migración sin autorización independiente.

Validación final de esta intervención: recompilación de aplicación y compilación de los tres auxiliares con **0 errores y 0 advertencias**; **714 pruebas .NET no SQL aprobadas**, más **16 regresiones puras de SnapshotJson aprobadas**; **29 pruebas JavaScript aprobadas**. Sin fallidas ni omitidas. Modelo EF y snapshot coincidentes mediante la prueba automatizada; `git diff --check` sin errores. El scaffolding de EF informa las advertencias preexistentes de precisión decimal implícita (no son advertencias del compilador); no se cambiaron esos contratos. No se ejecutaron SQL, seeds, migraciones ni campañas. La aplicación de la migración y las verificaciones de concurrencia, restricciones y rollback en SQL Server siguen pendientes.

## Validación del retiro del estado de anulación de factura — 12/12/2026

Cambio local posterior a `51f8bea`, sin commit ni publicación. Contrato y control previo de datos. Se conservan todas las evidencias históricas anteriores, que no se reatribuyen a esta modificación.

- `dotnet build MecaniCar360.sln --configuration Debug --no-restore -p:UseAppHost=false -v:q`: aprobado, 0 errores y 0 advertencias.
- `dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration Debug --no-restore -p:UseAppHost=false --filter 'FullyQualifiedName!~OnboardingSqlIntegrationTests&FullyQualifiedName!~FacturacionCircuitoSqlIntegrationTests&FullyQualifiedName!~ControlHistorialMigracionesSqlTests&FullyQualifiedName!~PermisosIndividualesSqlTests&FullyQualifiedName!~SeguridadCatalogoSqlTests' -v:q`: 893 aprobadas, 0 fallidas, 0 omitidas. Incluye comparación modelo/snapshot sin conexión SQL.
- Durante ambos comandos: MC360_CONCURRENCY_EXECUTE, MC360_INTEGRATION_12C1, MC360_CIRCUITO y MC360_E2E_EXECUTE en 0, sólo en el proceso de validación.
- Regresiones nuevas: valores persistidos 0/1 y contrato del enum; garantía rechazada para valores desconocidos 2, -1 y 99; guarda estática del rechazo de cobro y filtros positivos de indicadores. Esta última inspecciona código y no acredita ejecución de consultas SQL.
- El primer intento de build usó CierreB a nivel solución y fue rechazado con MSB4126: la solución no define esa configuración. Se utilizó Debug sin modificar configuraciones.
- `git diff --check`: aprobado. No se ejecutó SQL, host funcional, navegador ni migraciones. Compatibilidad de datos existentes y aceptación de CO11/CO12 pendientes.

### Comprobación de datos previa a publicación — 12/12/2026

Consulta realizada a las 17:30:39 (UTC−03:00), exclusivamente mediante SELECT y metadatos, sin iniciar la aplicación. Servidor confirmado por SERVERPROPERTY: `BOOK-JKTL5UI49E\CABRALPEDRO`; DB_NAME(): `MecaniCar360`; identidad efectiva: `BOOK-JKTL5UI49E\cabra`, autenticación Windows integrada. Se comprobó también ORIGINAL_LOGIN sin reproducir su identificador personal en esta documentación.

Destino identificado en appsettings.json; sin override de DefaultConnection detectado en archivos de entorno examinados, User Secrets, variables de proceso/usuario/equipo ni perfiles de lanzamiento. Los perfiles locales usan Development. El operador confirmó que esta misma instalación/base se utilizará para la entrega académica. No se utilizó una campaña aislada como sustituto de la base principal.

Metadatos: tabla `dbo.Facturas`, columnas `Id` y `Estado`, ambas int NOT NULL. Resultado: **total 0; Emitida (0): 0; Pagada (1): 0; NULL: 0; estados distintos de 0/1 o NULL: 0**. GROUP BY Estado e inventario de Id/Estado desconocidos devolvieron cero filas. La condición de compatibilidad queda satisfecha para este destino en el momento de la consulta; no certifica otras instalaciones ni cambios posteriores.

La conexión inicial dentro del sandbox falló antes de consultar; la conexión Windows integrada fuera del sandbox permitió los SELECT autorizados, sin cambiar certificados, permisos ni configuración. No se realizaron escrituras SQL, pruebas SQL, migraciones, seeds ni recalculado DVH/DVV.

Se reutilizan el build Debug sin errores/advertencias y las 893 pruebas no SQL del apartado anterior: no hubo cambios de código posteriores que requirieran repetirlos. La campaña focalizada de seis escenarios corresponde al cierre previo y NO verifica esta modificación de estados. Continúan pendientes la aceptación de navegador y la comprobación de cualquier instalación distinta de la inspeccionada. Los pendientes de datos descritos durante la implementación quedan resueltos sólo para el destino anterior; se conservan como antecedente.

## Autorregistro, correos y estados de turno (14/12/2026)

- **Autorregistro:** unidad no SQL (`AutorregistroCicloDeVidaTests`: opciones, plantilla, modelo, exclusión DVH) y 13 escenarios SQL (`AutorregistroSqlTests`) sobre una base descartable `MecaniCar360_Concurrency_<GUID>` ya eliminada: unicidad de correo consecutiva/equivalente/concurrente, cuenta activa, recordatorio único y su falla, activación, DNI duplicado, vencimiento aunque se abra el enlace, nuevo registro tras la limpieza, conservación de clientes del taller y de Personas con relaciones, activación contra limpieza. Resultado: 13 PASS; al final de cada caso DVH/DVV y claves foráneas válidos. Un nuevo registro posterior a las 48 h pero anterior a la limpieza recibe respuesta neutra y no crea Persona ni correo.
- **Turnos:** `EstadoTurno` = Confirmado(1), Finalizado(2), Cancelado(3), ClienteAusente(4); el valor 0 (Pendiente) fue retirado del modelo funcional sin migración (columna int). Se retiró la acción de confirmación manual (`TurnoService.ConfirmarAsync`, `TurnoController.Confirmar`, botón y caso SQL asociados). La patente `TURNO_CONFIRMAR` fue retirada: `InicializadorBD` elimina la patente y sus asociaciones con familias durante la inicialización de la seguridad, también en bases ya sembradas (`SeedPatenteRetiradaSqlTests`). CU-027 permanece solo como referencia histórica; el turno nace Confirmado y el ingreso del vehículo lo pasa a Finalizado. Un registro histórico con valor 0 se presenta como «Estado histórico retirado». Verificación: `TurnoEstadosTests` y suite no SQL (915 PASS).
- **Correos:** las plantillas se verifican con transporte simulado; las vistas previas HTML con datos ficticios se conservan en el archivo de desarrollo.

## Estados de la orden, ampliaciones y cierre (15/12/2026)

- **Sin SQL (PASS):** `EstadoOrdenStateTests` (matriz 8×8 definitiva y capacidades `AdmiteCierre`/`AdmiteAmpliacion`/`AdmiteSalidaStock`), `CierreOrdenAutorizacionTests` (patente `ORDEN_CERRAR` en GET/POST, antiforgery, modelo sin campos sensibles, estados que admiten cierre), `PresupuestoPresentacionTests` (decisión de ampliaciones) y la comparación modelo/snapshot con la migración `CierreOrdenYMaterialRecuperable`.
- **SQL sobre base descartable preparada con ConcurrencySetup (PASS, DVH/DVV y claves foráneas verificados al final de cada escenario)** — `CierreOrdenSqlTests`: rechazo inicial con consumibles utilizados y material recuperable; ampliación pendiente/rechazada/aprobada/sucesiva/reducida con conservación de la última versión aprobada y sin consumo duplicado; cierre desde Pendiente, Diagnóstico, EsperandoAprobación, Aprobado y EnReparación (registro de cierre, historial, auditoría, reintegros, facturación, pagos parciales, rechazo de sobrepago, entrega, sin garantía); cierre sin respuesta del cliente; cierre por imposibilidad técnica tras rechazo de ampliación; autorización (CLIENTE y MECANICO rechazados, CAJA y ADMIN permitidos) y validaciones sin persistencia; alta de `ORDEN_CERRAR` en bases ya sembradas.
- **Migración:** Up/Down/Up verificada en base descartable con conservación de un repuesto existente (`Recuperable` = 0). El `Down` no puede revertir la restricción si ya existen movimientos de reintegro, y elimina las tablas de cierre.
- **No ejecutado:** el arnés de concurrencia con identidad restringida (`SqlConcurrencyTests`); la integración SQL de `Onboarding` y `FacturacionCircuito`; navegador/responsive de las vistas nuevas (`Cerrar.cshtml`, botones de `Detalle.cshtml`).

### 16/12/2026 — Coherencia de materiales, reducciones y auditoría

- **Materiales:** la clasificación `Recuperable` es informativa. Se distingue el material de reparación (egresos generados por la aprobación de una versión, identificados por `StockService.PrefijoAprobacion`, y sus reintegros) de los egresos manuales, como los consumibles del diagnóstico. Sólo el material de reparación se declara al cerrar: lo utilizado o instalado se factura a los precios aprobados (sin superar lo autorizado) y el resto se reintegra con `ReintegroOrdenTrabajo`. Los consumibles del diagnóstico están comprendidos en su tarifa: no se facturan ni se reintegran. El rechazo inicial factura sólo el diagnóstico.
- **Reducciones:** con la reparación en curso (`EnReparacion`) una versión que reduce material ya descontado se rechaza al aprobarla (no se presume devolución); en `Aprobado` sí se reintegra lo quitado.
- **Auditoría:** la prueba de códigos emitidos extrae ahora todos los literales del primer argumento de cada `RegistrarOperacion/Onboarding/SesionAsync` (con paréntesis y ternarios anidados). Total detectado: 102, todos en el catálogo.
- **Resultados:** build 0 advertencias; suite sin SQL 935 PASS; SQL en base descartable `MecaniCar360_Concurrency_<GUID>` (creada y eliminada): `AutorregistroSqlTests` + `CierreOrdenSqlTests` 35/35 PASS (incluye las dos regresiones de la segunda revisión del PR #7), DVH/DVV y FKs verificados en cada caso. NO EJECUTADO: arnés de identidad restringida, `OnboardingSqlIntegrationTests`/`FacturacionCircuitoSqlIntegrationTests` (requieren `MC360_INTEGRATION_12C1`/`MC360_CIRCUITO*` y su propia base preparada), navegador.
- **Migración `CierreOrdenYMaterialRecuperable`:** el `Down` **no es seguro tras usar las funcionalidades**: borra las tablas de cierre y falla si existen movimientos de reintegro (no se eliminan movimientos históricos para forzarlo). Procedimiento soportado: `Up` (aditivo, `Recuperable` = 0); revertir sólo sobre bases sin uso, o restaurar un respaldo previo.

### 15/12/2026 — Segunda revisión del PR #7 (dos defectos)
- **Reintegro al lote correcto:** `ReintegrarInternoAsync` calculaba el neto por lote con todos los egresos y reintegros de la orden, de modo que un egreso manual posterior (p. ej. consumible del diagnóstico) podía desviar la devolución a otro lote. Ahora filtra los movimientos con el mismo criterio `EsMaterialDeReparacion` que `ComprometidoNetoAsync` (subconsulta traducible a SQL, sin duplicar la regla). Regresión: `CierreOrdenSqlTests.Reintegro_ConEgresoManualPosterior_VuelveAlLoteDeLaAprobacion` (lotes A y B de una unidad, egreso por aprobación del lote A, egreso manual del lote B, cierre con cero utilizadas: A=1, B=0, stock 1, un único reintegro al lote A, DVH/DVV válidos). Falla con la implementación anterior.
- **Confirmación tardía del recordatorio:** la confirmación posterior al envío invalidaba todas las invitaciones de la persona salvo la propia, incluidas las posteriores. Ahora, bajo el bloqueo de la persona, comprueba que la invitación confirmada siga vigente y solo invalida las de Id menor; el envío SMTP sigue fuera de la transacción. Regresión: `AutorregistroSqlTests` caso `ConfirmacionTardia` (reloj controlado y SMTP simulado con gancho `DuranteElEnvio`: A permanece invalidada, B vigente y activable, sin usuarios duplicados ni plazos extendidos). Falla con la implementación anterior.
- **Validación:** build `-t:Rebuild` CierreB 0 advertencias y 0 errores; suite sin SQL 935 PASS (2 omitidas); SQL en base descartable `AutorregistroSqlTests` + `CierreOrdenSqlTests` 35/35 PASS con DVH/DVV y FKs verificados; modelo y snapshot sin cambios pendientes; `git diff --check` limpio.

### 15/12/2026 — Cierre administrativo de órdenes rechazadas y alcance durante la reparación

- **Estado:** `Rechazado`→`Finalizado` (`AdmiteCierre`) con `CierreOrden` (resultado `PresupuestoInicialRechazado`); `Rechazado`→`Entregado` se conserva sólo para órdenes anteriores. `FacturaService` rechaza facturar una orden `Rechazado` sin cierre.
- **Sin SQL (PASS, 935):** matriz de transiciones y capacidades actualizada (`EstadoOrdenStateTests`) y `CierreOrdenAutorizacionTests` (Rechazado admite cierre).
- **Revisión del PR #7 (15/12/2026):** `RegresionPrRevisionTests` (comparación de alcance por unidad con precios distintos y `ModelState` inválido en `Cerrar`) y, en SQL descartable, imputación del material del cierre por línea aprobada (Id ascendente), cantidades no informadas rechazadas sin persistir, descarte de reducciones pendientes al iniciar la reparación y conservación del enlace anterior si falla el recordatorio. Limitación: `OnboardingSqlIntegrationTests` exige la base `MecaniCar360` y no se ejecutó; `FacturacionCircuitoSqlIntegrationTests` requiere una base con ADMIN existente y no se ejecutó.
- **SQL en base descartable (PASS 25/25, DVH/DVV y FKs verificados por caso):** `RechazoInicial_ExigeCierreAdministrativo_...` (sin materiales; consumible parcial + recuperable devuelto; ADMIN con todo utilizado/instalado; no se factura sin cierre; actores no autorizados; excedente; cierre único sin reintegros duplicados; facturación, pago y entrega) y `EnReparacion_SoloAmpliaciones_...` (modificación libre antes de iniciar; con reparación iniciada no se quitan trabajos ni materiales; ampliación válida; el rechazo conserva el alcance). Se adaptó `Ampliaciones_...` (la reducción durante la reparación ahora no se envía).
- **NO EJECUTADO:** arnés de identidad restringida, `OnboardingSql`/`FacturacionCircuitoSql` (opt-in propio), navegador y POST HTTP reales.

### ADMIN como mecánico (rama `feat/admin-como-mecanico`)

- **PASS (SQL sobre base descartable):** `AdminSinRolMecanico_EjerceComoMecanico_...` (listado, toma voluntaria, autoasignación, órdenes propias, diagnóstico, presupuesto, reparación y finalización de un ADMIN sin rol MECANICO; el rechazo del presupuesto por el ADMIN falla y la aprobación del cliente prospera; integridad DVH/DVV sin errores) y `ElegibilidadTecnica_CajaStockClienteInactivoYMecanico_...` (CAJA, STOCK, CLIENTE y ADMIN inactivo no son elegibles; sólo ADMIN asigna). Ambas fallan con el código anterior.
- **PASS (navegador, copia aislada):** con `ui_admin` (sólo ADMIN) aparece en el listado de mecánicos, toma una OT desde Pendientes y desde el detalle, se autoasigna otra, la ve en «Mis órdenes activas», registra diagnóstico, elabora y envía presupuesto, inicia y finaliza la reparación; el detalle lo identifica como mecánico asignado. El cliente propietario aprueba; el ADMIN sólo consulta. CAJA, STOCK y CLIENTE no acceden al listado de mecánicos ni a la asignación; CAJA no ve «Tomar» ni «Asignar»; MECANICO no asigna.
- **Corrección de prueba:** `CircuitoCompleto_...` crea su propio administrador (ya no usa `FirstAsync`) y pasa individualmente sobre una base recién inicializada.
