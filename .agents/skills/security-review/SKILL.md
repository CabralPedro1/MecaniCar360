---
name: security-review
description: Audita autenticacion, autorizacion, separacion Persona-Usuario y control de acceso por roles en MecaniCar360.
---

# Security Review - MecaniCar360

## Objetivo
Analizar la seguridad del sistema ASP.NET Core MVC.

## Procedimiento
1. Leer AGENTS.md y la documentacion de seguridad.
2. Identificar las entidades Persona, Usuario y Rol.
3. Verificar la separacion entre datos personales y credenciales.
4. Revisar autenticacion local y comprobar que no exista proveedor OAuth Google ni rutas de autenticacion externa; conservar las migraciones historicas.
5. Revisar autorizacion en controladores y servicios.
6. Verificar controles de acceso por roles y por recurso.
7. Revisar antiforgery, tokens y validaciones del servidor.
8. Identificar vulnerabilidades y riesgos comprobables.
9. Referenciar archivos, clases y metodos concretos.
10. Proponer correcciones antes de modificar codigo.

## Restricciones
- No modificar credenciales ni secretos.
- No alterar permisos sin autorizacion.
- No eliminar pruebas ni migraciones.
- No asumir que ocultar botones constituye autorizacion.
- No modificar codigo durante una auditoria.
