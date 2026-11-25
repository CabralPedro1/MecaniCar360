---
name: transaction-review
description: Analiza transacciones SQL, integridad de datos, concurrencia y rollback en las operaciones de MecaniCar360.
---

# Transaction Review - MecaniCar360

## Objetivo
Verificar la consistencia de las operaciones del taller.

## Procedimiento
1. Leer AGENTS.md y la documentacion del proyecto.
2. Identificar operaciones que modifican multiples entidades.
3. Revisar SaveChanges y transacciones explicitas.
4. Verificar limites de atomicidad.
5. Analizar concurrencia y condiciones de carrera.
6. Revisar integridad referencial y restricciones SQL.
7. Identificar posibles registros parciales.
8. Examinar escenarios de fallo y rollback.
9. Revisar pruebas existentes y escenarios SQL.
10. Presentar hallazgos con evidencia del codigo.

## Restricciones
- No ejecutar SQL destructivo.
- No modificar datos de produccion.
- No crear ni eliminar bases de datos.
- No aplicar migraciones sin autorizacion.
- No eliminar pruebas existentes.
- No modificar codigo durante una auditoria.
