# Patrones de diseño y evidencia para la defensa

Revisión estática al 25/11/2026, referencia `c10d0ee`. Se describe código existente, sin acreditar nuevas ejecuciones ni adjudicar trabajo a integrantes o iteraciones.

## Cuatro patrones adicionales a Singleton

### Composite: permisos jerárquicos

Participantes: [IComponentePermiso](../Patterns/Composite/IComponentePermiso.cs), [FamiliaPermiso](../Patterns/Composite/FamiliaPermiso.cs), [PatentePermiso](../Patterns/Composite/PatentePermiso.cs) y [RecorridoPermisos](../Patterns/Composite/RecorridoPermisos.cs). [PermisoService](../Services/PermisoService.cs), mediante `ConstruirComponentesAsync`, construye y consulta el grafo.

La familia contiene componentes y la patente es una hoja. Ambos ofrecen `TienePermiso` y `ObtenerPatentes`: el consumidor consulta una interfaz uniforme sin distinguir cada nivel. El recorrido respeta actividad y controla repetición/ciclos. La sesión, cuenta y asignaciones efectivas siguen siendo comprobadas por el servicio.

Ejemplo: resolver una patente heredada de una familia hija. Las pantallas de edición estructural están bloqueadas; la consulta jerárquica interna continúa funcionando.

```mermaid
classDiagram
    IComponentePermiso <|.. FamiliaPermiso
    IComponentePermiso <|.. PatentePermiso
    FamiliaPermiso o-- IComponentePermiso : hijos
    FamiliaPermiso ..> RecorridoPermisos : consulta
    PermisoService ..> IComponentePermiso : construye y consulta
    class IComponentePermiso {
        <<interface>>
        TienePermiso(patente)
        ObtenerPatentes()
    }
```

[ComposicionSeguridadTests](../tests/MecaniCar360.Tests/ComposicionSeguridadTests.cs) aporta comprobaciones de composición y ciclos del servicio; no se presenta como cobertura directa exhaustiva del grafo.

### Observer: notificación de presupuesto

Participantes: [OrdenSubject](../Patterns/Observer/OrdenSubject.cs), [IOrdenObserver](../Patterns/Observer/IOrdenObserver.cs), [EmailOrdenObserver](../Patterns/Observer/EmailOrdenObserver.cs). Integración: [PresupuestoService](../Services/PresupuestoService.cs) y registro DI en [Program](../Program.cs).

`OrdenSubject` recibe observadores, permite suscribir/desuscribir y recorre `ActualizarAsync`. `EnviarAprobacionAsync` utiliza el coordinador `EjecutarAsync`: confirma negocio y luego notifica. Si el correo falla después del commit, no se revierte el presupuesto; se comunica una advertencia. No hay garantía de entrega ni cola persistente de reintentos.

Ejemplo: enviar una versión de presupuesto a aprobación y avisar por correo al propietario después de persistirla.

```mermaid
classDiagram
    PresupuestoService --> OrdenSubject : después del commit
    OrdenSubject o-- IOrdenObserver : observadores
    IOrdenObserver <|.. EmailOrdenObserver
    EmailOrdenObserver --> EmailService
    class IOrdenObserver {
        <<interface>>
        ActualizarAsync(orden, evento)
    }
```

`NotificacionOrdenObserver` existe, pero no está registrado en la composición normal revisada. Las notificaciones internas se persisten directamente en la transacción del presupuesto: no atribuirlas a ese observador. El código acredita integración del correo; SMTP real y recepción requieren evidencia específica, no un test simulado.

### Strategy: medios de pago

Participantes: [IPagoStrategy](../Patterns/Strategy/IPagoStrategy.cs), [PagoEfectivoStrategy](../Patterns/Strategy/PagoEfectivoStrategy.cs), [PagoTarjetaStrategy](../Patterns/Strategy/PagoTarjetaStrategy.cs), [PagoTransferenciaStrategy](../Patterns/Strategy/PagoTransferenciaStrategy.cs) y [PagoStrategyFactory](../Patterns/Strategy/PagoStrategyFactory.cs).

[FacturaService.RegistrarPagoAsync](../Services/FacturaService.cs) selecciona por `MetodoPago` y llama a `Procesar`. El contrato separa esa elección de las validaciones y persistencia del cobro. Crédito y débito comparten estrategia de tarjeta.

```mermaid
classDiagram
    FacturaService ..> PagoStrategyFactory : selecciona
    PagoStrategyFactory ..> IPagoStrategy : devuelve
    FacturaService ..> IPagoStrategy : Procesar
    IPagoStrategy <|.. PagoEfectivoStrategy
    IPagoStrategy <|.. PagoTarjetaStrategy
    IPagoStrategy <|.. PagoTransferenciaStrategy
    class IPagoStrategy {
        <<interface>>
        Procesar(pago)
    }
```

**Limitación explícita:** las tres implementaciones asignan `Pagado` y completan la tarea, con resultados equivalentes. No procesan bancos, tarjetas ni transferencias reales. Es Strategy integrado con variación funcional mínima simulada, no una pasarela. La selección del medio es el ejemplo defendible; no afirmar algoritmos bancarios distintos. La fábrica es simple, no un quinto patrón GoF Factory Method. Las pruebas de facturación no acreditan procesamiento externo.

### Template Method: preparación y transporte de correo

[EmailService](../Services/EmailService.cs) fija en `EnviarCorreoAsync` la secuencia: validar argumentos/configuración, construir cliente SMTP y mensaje, invocar `EnviarMensajeAsync` y liberar recursos. La operación principal no es virtual; el paso protegido de transporte sí lo es. La clase base ofrece una implementación SMTP predeterminada.

[CapturedEmail](../tests/MecaniCar360.E2EHost/TestComposition.cs) y `CorreoSimulado` en [EmisionCorreoCuentaTests](../tests/MecaniCar360.Tests/EmisionCorreoCuentaTests.cs) sustituyen sólo el transporte. Se conserva la preparación y se evita SMTP real en esos dobles. No es una selección pública de proveedor ni permite omitir validaciones.

```mermaid
classDiagram
    EmailService <|-- CapturedEmail
    EmailService <|-- CorreoSimulado
    class EmailService {
        EnviarCorreoAsync(destino, asunto, cuerpo, esHtml)
        #EnviarMensajeAsync(smtp, mail)
    }
    class CapturedEmail {
        #EnviarMensajeAsync(smtp, mail)
    }
    class CorreoSimulado {
        #EnviarMensajeAsync(smtp, mail)
    }
```

Ejemplo: capturar un correo o simular fallo manteniendo la misma preparación. Se aprovecha especialmente en infraestructura de pruebas. [E2EInfrastructureTests](../tests/MecaniCar360.Tests/E2EInfrastructureTests.cs), [EmisionCorreoCuentaTests](../tests/MecaniCar360.Tests/EmisionCorreoCuentaTests.cs) y [ActivacionAdminTests](../tests/MecaniCar360.Tests/ActivacionAdminTests.cs) contienen comprobaciones con transporte simulado. Se identificó su código; no se ejecutaron durante esta revisión.

## Qué no se contabiliza

- Singleton queda fuera de los cuatro requeridos. `AddSingleton` expresa un ciclo de vida DI; por sí solo no demuestra el Singleton clásico con construcción controlada.
- [State](../Patterns/State/OrdenStateService.cs) es parcial: handlers y enum no concentran las reglas completas de transición del taller.
- [Facade](../Patterns/Facade/MecaniCarFacade.cs) es un envoltorio limitado, sin consumo funcional completo demostrado.
- [Memento](../Patterns/Memento/PresupuestoOriginator.cs) contiene captura/restauración, sin integración funcional demostrada en el circuito actual.
- MVC, DI y EF Core explican arquitectura y tecnología; no se suman automáticamente como patrones GoF propios.

## Cuatro iteraciones: evidencia pendiente de clasificación

El repositorio aporta código, commits, casos de uso y resultados de campañas. No se encontró una correspondencia verificable que delimite las cuatro iteraciones y sus responsables. No convertir fechas de commits/campañas en fechas de iteración por inferencia.

| Iteración | Tratamiento en la memoria | Información necesaria |
|---|---|---|
| 1 | Profundización individual: problema, decisiones y contribución propia respaldados por evidencia | Alcance aprobado, fechas, entregable, responsables y participación individual |
| 2 | Sección independiente: aporte al proyecto y vínculo con las otras iteraciones | Alcance, evidencias y participación confirmados |
| 3 | Sección independiente: cambios y validaciones respecto de la anterior | Alcance, evidencias y participación confirmados |
| 4 | Profundización individual: cierre, validaciones y límites, sin atribuir todo el código actual a esta etapa | Alcance aprobado, fechas, entregable, responsabilidades y participación individual |

Para completar cada sección: consultar consigna/actas del equipo, vincular commits o PR específicos y citar casos de uso/resultados con fecha y campaña. Separar implementación, pruebas automatizadas y aceptación manual. Cada autor debe confirmar su participación; este documento no la adjudica.

Fuentes reutilizables: [casos de uso](CASOS-DE-USO.md), [aceptación](ACEPTACION-1.0.md), [plan de cierre](PLAN-CIERRE.md), [pruebas](testing.md), [campañas SQL](../tests/MecaniCar360.ConcurrencyTests/README.md) y [E2E](../tests/e2e/README.md). Existencia de un test no prueba ejecución; un cierre SQL no certifica SMTP, navegador ni otras campañas.
