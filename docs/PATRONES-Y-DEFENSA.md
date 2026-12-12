# Patrones de diseño y evidencia para la defensa

Limpieza 11/12/2026: se verificaron consumidores de Strategy en FacturaService, State en diagnóstico/OT/presupuesto, Composite en PermisoService y Observer en PresupuestoService. El retiro de OAuth no altera estos consumidores. Singleton no requiere implementación adicional.

Revisión del código actual. Se describe la implementación y sus límites sin adjudicar trabajo a integrantes o iteraciones. No se infiere que una prueba externa, SMTP o SQL haya sido ejecutada si no se informa expresamente.

## Cuatro patrones seleccionados para el requisito académico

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

[ComposicionSeguridadTests](../tests/MecaniCar360.Tests/ComposicionSeguridadTests.cs) comprueba ciclos en el servicio de seguridad. [PatronesAcademicosTests](../tests/MecaniCar360.Tests/PatronesAcademicosTests.cs) ejercita directamente la composición anidada, permisos inactivos, duplicados y ciclos por referencia.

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

Las notificaciones internas se persisten directamente en la transacción del presupuesto; no atribuirlas al Observer. El Observer funcional es el de correo, ejecutado después del commit. [PatronesAcademicosTests](../tests/MecaniCar360.Tests/PatronesAcademicosTests.cs) comprueba suscripción, notificación y baja del `OrdenSubject`; no demuestra entrega SMTP real.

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

La estrategia de descuento también se usa en `FacturaService`; [ComprasDescuentosYNegocioRegresionTests](../tests/MecaniCar360.Tests/ComprasDescuentosYNegocioRegresionTests.cs) cubre el cálculo porcentual. Las pruebas SQL de facturación no se ejecutaron en esta validación.

### State: transiciones de órdenes de trabajo

Participantes: [OrdenStateService](../Patterns/State/OrdenStateService.cs), `IEstadoOrdenHandler` y los handlers concretos. Los consumidores son `DiagnosticoService`, `OrdenTrabajoService` y `PresupuestoService`.

Las operaciones de negocio seleccionan un handler para registrar el nuevo estado y su historial; `OrdenStateService` centraliza el cambio e impide cambiar una orden entregada. Las precondiciones completas y la elección de transición permanecen en los servicios de negocio. Es una implementación activa y acotada del patrón, no una máquina de estados completa ni una matriz de transiciones autorizadas.

[PatronesAcademicosTests](../tests/MecaniCar360.Tests/PatronesAcademicosTests.cs) verifica un cambio con historial y el bloqueo de una orden entregada. No se atribuye a estas pruebas cobertura de los flujos SQL del taller.

### Implementación adicional no contabilizada: Template Method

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

Ejemplo: capturar un correo o simular fallo manteniendo la misma preparación. Es un patrón presente en el transporte de correo, pero no integra los cuatro seleccionados para el requisito. [E2EInfrastructureTests](../tests/MecaniCar360.Tests/E2EInfrastructureTests.cs), [EmisionCorreoCuentaTests](../tests/MecaniCar360.Tests/EmisionCorreoCuentaTests.cs) y [ActivacionAdminTests](../tests/MecaniCar360.Tests/ActivacionAdminTests.cs) contienen comprobaciones con transporte simulado.

## Elementos retirados y alcance del requisito

- El requisito académico se cumple con Strategy, State, Composite y Observer; Singleton no se suma ni requiere una implementación GoF adicional. Los registros de ciclo de vida DI y el acceso a datos se conservaron.
- Facade era una delegación de dos métodos hacia `PresupuestoService`, registrada sin consumidores. Se retiraron la clase y el registro; las operaciones siguen disponibles en el servicio.
- Las seis clases Memento de presupuesto y diagnóstico no tenían consumidores ni pruebas; se retiraron sin afectar entidades ni persistencia.
- `NotificacionOrdenObserver` no tenía registro ni consumidor y se retiró. `EmailOrdenObserver` y su integración posterior al commit se conservan.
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
