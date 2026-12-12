# Validación del onboarding 12C.1

## Integración SQL/HTTP optativa

`OnboardingSqlIntegrationTests` utiliza servicios productivos, SQL Server y una
instancia temporal de la aplicación para las peticiones HTTP. No sustituye la
autorización, las cookies, los filtros antiforgery ni DVH/DVV.

Requiere la base local de desarrollo ya migrada, con seed e integridad válidos.
Nunca crea/reinicializa bases ni aplica migraciones explícitamente. Antes de
arrancar la aplicación comprueba que no haya migraciones pendientes.

Desde la raíz del repositorio, en PowerShell:

```powershell
dotnet build MecaniCar360.csproj --configuration Check12C -p:UseAppHost=false
$env:MC360_INTEGRATION_12C1 = '1'
$env:MC360_TEST_CONNECTION = 'Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=MecaniCar360;Integrated Security=True;TrustServerCertificate=True'
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --configuration Check12C -p:UseAppHost=false --logger 'console;verbosity=detailed'
Remove-Item Env:MC360_INTEGRATION_12C1
Remove-Item Env:MC360_TEST_CONNECTION
```

Sin opt-in, la prueba SQL figura como omitida, nunca como PASS. No ejecutar dos
instancias de esta prueba simultáneamente. Cada ejecución usa un prefijo aleatorio
`TEST12C1_`, correos `example.invalid` y contraseñas ficticias en memoria. El envío
se captura mediante la extensión ya existente de EmailService y un servidor SMTP
de prueba exclusivamente loopback para el proceso HTTP, sin entrega externa.
Las cuentas de prueba se activan mediante el flujo local de invitación. No se imprimen tokens, contraseñas, cookies o hashes.

La limpieza sólo elimina los fixtures de ese prefijo y sus relaciones/auditorías,
mediante SaveChanges de EF para mantener DVH/DVV. El proceso HTTP propio se detiene.
Ante cierre forzado del proceso de tests, comprobar el prefijo informado: no borrar
filas protegidas mediante SQL ni recalcular la línea base para ocultar un error.

## Alcance actual

Google OAuth fue retirado definitivamente. La prueba SQL mixta utiliza ahora cuentas locales activadas por invitación y conserva recuperación, exclusión de cuentas internas, contacto, DNI y autorización HTTP. Fue adaptada y compilada, pero no ejecutada contra SQL en esta limpieza. El procedimiento OAuth anterior no es aplicable; consultar Git para el antecedente.
