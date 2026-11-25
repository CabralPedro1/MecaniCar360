param([Parameter(Mandatory=$true)][string]$Manifiesto,[switch]$SoloArchivos)
$ErrorActionPreference='Stop'

. (Join-Path $PSScriptRoot 'E2E.Comun.ps1')
$layout=Get-E2ELayout; Assert-E2EDeployment $layout
$env:MC360_E2E_PREPARE='0'
$env:MC360_CONCURRENCY_EXECUTE='0'
$env:MC360_INTEGRATION_12C1='0'
$env:MC360_E2E_EXECUTE='0'
Set-E2EManifest -Manifiesto $Manifiesto
Assert-E2ECredentialAccess
if($layout.Deployed){
    & $layout.Dotnet $layout.Host --verify-package
    if($LASTEXITCODE -ne 0){throw 'Publicacion MVC incompleta'}
}
& $layout.Dotnet dev-certs https --check
if ($LASTEXITCODE -ne 0) { throw 'Certificado HTTPS no disponible para esta identidad. No se crea ni confia automaticamente.' }
& $layout.Node (Join-Path $layout.E2E 'preflight.mjs')
if ($LASTEXITCODE -ne 0) { throw 'Chromium, origen o puerto no disponible' }
$dll=$layout.Host
if (!(Test-Path -LiteralPath $dll)) { throw 'Host no compilado o inaccesible' }
if($layout.Deployed){
    $probe=Join-Path $layout.Results ('write-probe-'+[guid]::NewGuid().ToString('N')+'.tmp')
    $stream=$null
    try{$stream=[IO.File]::Open($probe,'CreateNew','Write','None')}
    finally{if($stream){$stream.Dispose();Remove-Item -LiteralPath $probe}}
}
if($SoloArchivos){'PREFLIGHT_FILES_OK; SQL y MVC no ejecutados';exit 0}
try {
    $env:MC360_E2E_PREFLIGHT='1'
    & $layout.Dotnet $dll --preflight
    $code=$LASTEXITCODE
} finally { $env:MC360_E2E_PREFLIGHT='0' }
if ($code -ne 0) { throw 'Preflight SQL fallido. No cambiar permisos ni reparar datos automaticamente.' }
'PREFLIGHT_E2E_OK; identidad real; SQL SELECT; MVC y pruebas no iniciados'
