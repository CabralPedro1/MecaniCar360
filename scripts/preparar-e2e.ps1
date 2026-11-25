param([switch]$ConfirmarCreacion,[switch]$ConfirmarPermisos,[string]$Url='https://localhost:7275')
$ErrorActionPreference='Stop'
if (!$ConfirmarCreacion -or !$ConfirmarPermisos) { throw 'Requiere autorizacion de creacion y permisos. No se ejecuto SQL.' }
$repo=Split-Path -Parent $PSScriptRoot
$dll=Join-Path $repo 'tests\MecaniCar360.ConcurrencySetup\bin\CierreB\net8.0\MecaniCar360.ConcurrencySetup.dll'
if (!(Test-Path -LiteralPath $dll)) { throw 'Compilar preparador CierreB primero' }
$env:MC360_CONCURRENCY_EXECUTE='0'
$env:MC360_INTEGRATION_12C1='0'
$env:MC360_E2E_EXECUTE='0'
$env:MC360_E2E_URL=$Url
try {
    $env:MC360_E2E_PREPARE='1'
    & dotnet $dll prepare-e2e --confirm-create-isolated --confirm-grant-host
    $code=$LASTEXITCODE
} finally { $env:MC360_E2E_PREPARE='0' }
if ($code -ne 0) { throw 'Preparacion detenida. Conservar evidencia. No repetir automaticamente.' }
