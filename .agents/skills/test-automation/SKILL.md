---
name: test-automation
description: Analiza, organiza y automatiza las pruebas de MecaniCar360 mediante .NET, PowerShell, GitHub Actions, Playwright y SQL Server, generando evidencias reproducibles.
---

# Test Automation - MecaniCar360

## Objetivo

Construir un sistema de validacion automatizada, reproducible
y seguro para MecaniCar360.

Reducir las verificaciones manuales y permitir que el proyecto
pueda validarse mediante un unico comando.

La automatizacion debe reutilizar las pruebas existentes
antes de proponer nuevas herramientas o implementaciones.

## Contexto tecnologico

- ASP.NET Core MVC.
- C# y .NET.
- Entity Framework Core.
- SQL Server.
- Razor y Bootstrap.
- PowerShell en Windows.
- Git y GitHub.
- Playwright para pruebas de navegador.

## Fase 1 - Diagnostico obligatorio

Antes de modificar archivos:

1. Leer AGENTS.md.
2. Revisar la estructura de la solucion.
3. Identificar todos los proyectos de pruebas.
4. Revisar los scripts existentes.
5. Identificar pruebas unitarias y de integracion.
6. Identificar pruebas de concurrencia.
7. Revisar el harness SQL existente.
8. Revisar las pruebas de navegador.
9. Identificar dependencias y configuraciones necesarias.
10. Detectar duplicaciones y verificaciones manuales.

Entregar un diagnostico con rutas concretas.

No modificar codigo durante esta fase.

## Fase 2 - Script centralizado

Proponer un script:

scripts/validar.ps1

El script debe permitir ejecutar diferentes modalidades.

### Modo Rapido

- Restaurar dependencias cuando corresponda.
- Compilar el proyecto.
- Ejecutar pruebas que no requieren SQL.
- Informar resultados.
- Devolver un codigo de salida distinto de cero ante fallos.

### Modo Completo

- Ejecutar las validaciones del modo rapido.
- Ejecutar pruebas de integracion seguras.
- Generar reportes TRX.
- Generar cobertura cuando sea compatible.
- Ejecutar analisis estatico disponible.
- Generar un resumen final.

### Modo SQL

- Utilizar exclusivamente una base de datos aislada.
- Verificar explicitamente el entorno.
- Ejecutar pruebas SQL autorizadas.
- Registrar resultados y errores.
- Verificar rollback y concurrencia.

El modo SQL nunca debe ejecutarse implicitamente
desde los modos Rapido o Completo.

## Fase 3 - Seguridad del entorno

Antes de ejecutar pruebas que modifiquen datos:

1. Verificar la cadena de conexion.
2. Identificar servidor y base de datos.
3. Rechazar configuraciones de produccion.
4. Exigir una base dedicada a pruebas.
5. Solicitar autorizacion para operaciones destructivas.
6. Evitar el uso de credenciales reales.
7. No registrar secretos en archivos de resultados.

No crear, eliminar ni restaurar bases de datos
sin autorizacion expresa.

## Fase 4 - GitHub Actions

Proponer un workflow:

.github/workflows/validacion.yml

Debe permitir:

- Ejecutar validaciones en Pull Requests.
- Ejecutar validaciones en pushes relevantes.
- Restaurar dependencias.
- Compilar la solucion.
- Ejecutar pruebas compatibles con CI.
- Publicar resultados y evidencias.
- Fallar cuando las pruebas obligatorias fallen.

No incluir pruebas SQL que requieran una base real
sin preparar previamente un entorno aislado.

No almacenar credenciales en el repositorio.

## Fase 5 - Playwright

Revisar las pruebas de navegador existentes.

Distinguir entre:

- Playwright MCP para exploracion asistida.
- Playwright Test para pruebas automatizadas.

Priorizar recorridos funcionales:

1. Inicio y cierre de sesion.
2. Registro y consulta de vehiculos.
3. Solicitud y confirmacion de turnos.
4. Ingreso de vehiculos.
5. Creacion y asignacion de ordenes de trabajo.
6. Aprobacion y rechazo de presupuestos.
7. Restricciones de acceso por roles.
8. Consulta administrativa de auditoria.

Utilizar cuentas y datos ficticios.

No ejecutar pruebas contra produccion.

## Fase 6 - Cobertura

Evaluar la cobertura de codigo existente.

Identificar:

- Componentes sin pruebas.
- Servicios criticos.
- Controladores sensibles.
- Operaciones transaccionales.
- Autenticacion y autorizacion.
- Validaciones de negocio.

No imponer porcentajes arbitrarios de cobertura.

Priorizar la calidad de las pruebas
sobre la cantidad de pruebas.

## Fase 7 - Evidencias

Generar resultados en un directorio similar a:

artifacts/validacion/

Incluir cuando corresponda:

- Compilacion.
- Resultados TRX.
- Cobertura.
- Logs de ejecucion.
- Capturas de navegador.
- Resumen de validaciones.

Los archivos generados no deben incluir secretos
ni datos personales reales.

Evitar incorporar resultados temporales al repositorio.

## Fase 8 - Integracion con otras skills

Coordinarse con:

- security-review.
- transaction-review.
- frontend-review.
- audit-review.

No duplicar sus responsabilidades.

Cuando se detecten problemas de seguridad,
integridad o interfaz, informar la skill correspondiente.

## Fase 9 - Criterios de aceptacion

La automatizacion debe cumplir:

1. Poder ejecutarse sin Codex.
2. Ofrecer comandos documentados.
3. Producir resultados reproducibles.
4. Devolver codigos de salida correctos.
5. Conservar las pruebas existentes.
6. Evitar operaciones destructivas implicitas.
7. Generar evidencias verificables.
8. Funcionar en el entorno Windows del proyecto.
9. Ser compatible con GitHub Actions cuando corresponda.
10. Informar claramente pruebas omitidas y fallidas.

## Restricciones

- Respetar AGENTS.md.
- No eliminar pruebas existentes.
- No eliminar migraciones.
- No modificar migraciones historicas.
- No ejecutar SQL destructivo.
- No alterar datos reales.
- No modificar reglas de negocio.
- No instalar dependencias innecesarias.
- No modificar codigo durante el diagnostico.
- No hacer commits ni pushes automaticamente.
- Presentar un plan antes de implementar cambios.

## Entregables

1. Inventario de pruebas existentes.
2. Diagnostico de automatizacion.
3. Plan incremental de mejoras.
4. Propuesta de scripts PowerShell.
5. Propuesta de GitHub Actions.
6. Estrategia de pruebas de navegador.
7. Estrategia de pruebas SQL aisladas.
8. Reportes y evidencias reproducibles.
9. Instrucciones de ejecucion sin Codex.
