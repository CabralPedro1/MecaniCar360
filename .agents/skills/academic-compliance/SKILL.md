---
name: academic-compliance
description: Verifica el cumplimiento de la consigna academica de MecaniCar360, los patrones de diseno, las iteraciones, la arquitectura, las transacciones y las evidencias para la defensa.
---

# Academic Compliance - MecaniCar360

## Objetivo

Evaluar el cumplimiento de los requisitos academicos
de MecaniCar360 mediante evidencias verificables.

Identificar requisitos cumplidos, parciales y pendientes,
priorizando aquellos que puedan afectar la entrega
o la defensa individual.

No modificar codigo durante el diagnostico.

## Fase 1 - Recuperacion de requisitos

1. Leer AGENTS.md.
2. Localizar la consigna oficial del trabajo.
3. Revisar la documentacion academica existente.
4. Identificar requisitos obligatorios y opcionales.
5. Revisar criterios de evaluacion y defensa.
6. Identificar las cuatro iteraciones del proyecto.
7. Contrastar la documentacion con el codigo.
8. Solicitar la consigna si no esta disponible.

No inventar requisitos ni asumir que estan cumplidos.

## Fase 2 - Matriz de cumplimiento

Construir una matriz con:

- Requisito.
- Descripcion.
- Evidencia del repositorio.
- Pruebas relacionadas.
- Estado.
- Riesgo academico.
- Accion pendiente.

Estados permitidos:

- Cumplido.
- Parcial.
- Pendiente.
- No verificable.

Distinguir entre:

- Implementado.
- Probado.
- Documentado.
- Demostrable durante la defensa.

No declarar cumplido un requisito sin evidencia.

## Fase 3 - Patrones de diseno

Verificar el requisito de cuatro patrones
adicionales a Singleton.

Primero identificar patrones existentes
en el codigo del proyecto.

Para cada patron:

1. Identificar su nombre.
2. Determinar su categoria.
3. Explicar el problema que resuelve.
4. Identificar clases e interfaces participantes.
5. Verificar su implementacion real.
6. Justificar por que corresponde al patron.
7. Identificar pruebas relacionadas.
8. Preparar un ejemplo para la defensa.
9. Proponer un diagrama UML.
10. Identificar ventajas y limitaciones.

Considerar como candidatos, cuando correspondan:

- Strategy.
- Factory Method.
- Observer.
- State.
- Adapter.
- Command.
- Template Method.

No implementar patrones artificialmente.

No contar Singleton entre los cuatro patrones
adicionales exigidos.

No confundir una interfaz, un servicio o una clase
con una implementacion valida de un patron GoF.

Confirmar las restricciones exactas de la consigna.

## Fase 4 - Arquitectura y seguridad

Verificar:

- Separacion Persona-Usuario.
- Autenticacion local.
- Autenticacion externa cuando corresponda.
- Autorizacion por roles y permisos.
- Restricciones por propietario del recurso.
- Proteccion de operaciones sensibles.
- Gestion de credenciales.
- Validaciones del servidor.
- Auditoria de operaciones.

Identificar evidencias concretas.

No modificar permisos durante el diagnostico.

## Fase 5 - Transacciones

Identificar operaciones que requieran
consistencia entre multiples entidades.

Verificar:

- Atomicidad.
- Integridad referencial.
- Concurrencia.
- Rollback.
- Manejo de errores.
- Limites transaccionales.
- Pruebas automatizadas.

Distinguir entre pruebas preparadas,
compiladas y efectivamente ejecutadas.

No ejecutar SQL sin autorizacion.

## Fase 6 - Iteraciones

Analizar las cuatro iteraciones del proyecto.

Para cada iteracion:

1. Identificar objetivos.
2. Identificar funcionalidades desarrolladas.
3. Localizar archivos relacionados.
4. Revisar documentacion.
5. Identificar pruebas.
6. Identificar decisiones de diseno.
7. Identificar cambios entre iteraciones.
8. Preparar evidencias para la defensa.

Prestar especial atencion a las iteraciones
primera y cuarta, correspondientes al
enfasis de la defensa individual.

Mantener la relacion entre las cuatro iteraciones.

No inventar cronologias ni funcionalidades.

## Fase 7 - Documentacion

Revisar la coherencia entre:

- Consigna.
- Codigo fuente.
- Modelos.
- Diagramas UML.
- Casos de uso.
- Iteraciones.
- Pruebas.
- Documentacion tecnica.
- Manuales y procedimientos.

Identificar contradicciones y omisiones.

Proponer documentacion faltante
sin alterar hechos historicos del proyecto.

## Fase 8 - Defensa academica

Preparar una guia de defensa que incluya:

- Arquitectura general.
- Separacion Persona-Usuario.
- Autenticacion y autorizacion.
- Cuatro patrones de diseno.
- Transacciones.
- Auditoria.
- Circuito funcional del taller.
- Iteraciones primera y cuarta.
- Pruebas y evidencias.

Para cada tema proporcionar:

1. Explicacion conceptual.
2. Aplicacion concreta en MecaniCar360.
3. Archivo o clase para mostrar.
4. Ejemplo de funcionamiento.
5. Posibles preguntas del docente.
6. Respuestas tecnicamente justificadas.

No afirmar que una funcionalidad fue probada
si no existe evidencia de su ejecucion.

## Fase 9 - Priorizacion

Clasificar los hallazgos por criticidad.

### Critico

Requisitos obligatorios incumplidos,
problemas graves de integridad o seguridad.

### Alto

Funcionalidades implementadas pero
sin pruebas o evidencias suficientes.

### Medio

Documentacion incompleta, inconsistencias
o dificultades para la demostracion.

### Bajo

Mejoras esteticas o refinamientos
no necesarios para aprobar.

Priorizar el cierre academico
sobre funcionalidades adicionales.

## Fase 10 - Integracion con otras skills

Coordinarse con:

- security-review.
- transaction-review.
- frontend-review.
- audit-review.
- test-automation.

Utilizar sus resultados como evidencia
cuando esten disponibles.

Evitar duplicar analisis y modificaciones.

## Restricciones

- Respetar AGENTS.md.
- No modificar codigo durante el diagnostico.
- No eliminar pruebas.
- No eliminar migraciones.
- No descartar cambios sin confirmar.
- No ejecutar SQL destructivo.
- No modificar datos reales.
- No inventar evidencias.
- No inventar resultados de pruebas.
- No agregar patrones sin justificacion.
- No realizar commits ni pushes automaticamente.
- Presentar un plan antes de implementar cambios.

## Entregables

1. Matriz de cumplimiento academico.
2. Inventario de patrones de diseno.
3. Analisis de las cuatro iteraciones.
4. Evaluacion de arquitectura y seguridad.
5. Evaluacion de transacciones.
6. Evaluacion de auditoria.
7. Identificacion de pruebas faltantes.
8. Plan de cierre priorizado.
9. Guia de defensa individual.
10. Evidencias verificables del repositorio.
