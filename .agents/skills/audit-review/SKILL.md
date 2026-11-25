---
name: audit-review
description: Analiza y mejora la auditoria funcional de MecaniCar360, incluyendo sesiones, seguridad, turnos, ordenes de trabajo, presupuestos y stock.
---

# Audit Review - MecaniCar360

## Objetivo

Evolucionar el modulo de auditoria existente para permitir
al administrador consultar las operaciones relevantes del sistema.

La solucion debe respetar ASP.NET Core MVC, Entity Framework Core,
SQL Server, Razor, Bootstrap y la arquitectura actual del proyecto.

## Estado actual conocido

La auditoria existente cubre sesiones y operaciones del taller, incluidas
mutaciones de compatibilidad de repuestos. Verificar cada evento en el codigo
y sus pruebas; no asumir que la cobertura se limita al inicio de sesion.

Se debe conservar esta funcionalidad y ampliarla sin duplicar
innecesariamente entidades, tablas o servicios.

## Fase 1 - Diagnostico obligatorio

Antes de modificar codigo:

1. Leer AGENTS.md y la documentacion del proyecto.
2. Localizar la auditoria actualmente implementada.
3. Identificar entidades, servicios, controladores y vistas.
4. Revisar la estructura de la base de datos.
5. Determinar que eventos se registran actualmente.
6. Identificar problemas de seguridad e integridad.
7. Evaluar si conviene reutilizar la estructura existente.
8. Presentar un diagnostico con referencias a archivos reales.

No modificar codigo durante esta fase.

## Fase 2 - Auditoria de sesiones

Conservar los registros actuales e incorporar, cuando corresponda:

- Inicio de sesion exitoso.
- Cierre de sesion.
- Intentos de autenticacion fallidos.
- Usuario responsable, cuando pueda identificarse.
- Fecha y hora.
- Metodo de autenticacion.
- Resultado de la operacion.

Nunca almacenar contrasenas, tokens, cookies ni secretos.

## Fase 3 - Auditoria de operaciones

### Turnos

Registrar eventos relevantes de:

- Creacion de turnos.
- Confirmacion de turnos.
- Cancelacion de turnos.
- Reprogramacion de turnos.

### Ordenes de trabajo

Registrar eventos relevantes de:

- Creacion de ordenes.
- Asignacion de mecanicos.
- Toma voluntaria de ordenes.
- Cambios de estado.
- Finalizacion de trabajos.

### Presupuestos

Registrar eventos relevantes de:

- Creacion de presupuestos.
- Modificacion de presupuestos.
- Aprobacion por parte del cliente.
- Rechazo por parte del cliente.

### Stock

Registrar eventos relevantes de:

- Ingreso de repuestos.
- Egreso de repuestos.
- Ajustes de stock.
- Consumo de repuestos en reparaciones.

### Seguridad

Evaluar el registro de:

- Activacion y desactivacion de cuentas.
- Modificaciones de roles.
- Modificaciones de permisos.
- Cambios relevantes de seguridad.

No registrar datos sensibles.

## Fase 4 - Modelo de datos

Evaluar si conviene reutilizar las tablas existentes
o implementar una estructura comun de auditoria.

Cada evento deberia incluir, cuando corresponda:

- Identificador unico.
- Fecha y hora UTC.
- Usuario responsable.
- Tipo de operacion.
- Entidad afectada.
- Identificador de la entidad.
- Descripcion.
- Resultado.
- Identificador de correlacion.

No crear migraciones sin autorizacion.

## Fase 5 - Interfaz administrativa

Proponer un modulo accesible desde:

Seguridad > Auditoria

La interfaz debe incluir:

1. Grilla de registros con paginacion.
2. Filtros por fecha.
3. Filtros por usuario.
4. Filtros por tipo de operacion.
5. Ordenamiento por fecha.
6. Boton Ver detalle.
7. Vista de detalle del evento.
8. Mensajes cuando no existan resultados.
9. Diseno responsive.
10. Acceso restringido al administrador autorizado.

Mantener el estilo visual de MecaniCar360.

La auditoria debe ser de solo lectura desde la interfaz.

## Fase 6 - Integridad y transacciones

Verificar:

1. Que los eventos exitosos correspondan a operaciones confirmadas.
2. Que no se registren exitos falsos ante un rollback.
3. Que la auditoria no rompa transacciones existentes.
4. Que los intentos fallidos puedan registrarse de forma segura.
5. Que no se generen eventos duplicados.
6. Que los registros historicos esten protegidos.
7. Que los errores de auditoria tengan un tratamiento definido.

No asumir que una interfaz de solo lectura garantiza
la inmutabilidad de los datos.

## Fase 7 - Pruebas

Preparar pruebas para verificar:

- Registro correcto de eventos.
- Identificacion del usuario.
- Fechas y referencias.
- Restricciones de autorizacion.
- Filtros y paginacion.
- Ausencia de informacion sensible.
- Integridad transaccional.
- Comportamiento ante errores y rollback.
- Compatibilidad con las pruebas existentes.

Utilizar Playwright MCP para revisar la interfaz
cuando este disponible.

## Restricciones

- Respetar AGENTS.md.
- No eliminar la auditoria existente.
- No eliminar pruebas.
- No modificar migraciones historicas.
- No ejecutar SQL destructivo.
- No alterar roles ni permisos sin autorizacion.
- No modificar datos reales sin autorizacion.
- No incorporar frameworks nuevos innecesariamente.
- No modificar codigo durante el diagnostico.
- Presentar un plan antes de implementar cambios.

## Entregables

1. Diagnostico de la auditoria actual.
2. Comparacion con la auditoria propuesta.
3. Plan de implementacion priorizado.
4. Identificacion de archivos involucrados.
5. Riesgos de seguridad e integridad.
6. Pruebas necesarias.
7. Evidencias para la defensa academica.
