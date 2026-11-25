param(
    [ValidateSet('Rapido','Circuito','Completo','Visual')][string]$Modo = 'Rapido',
    [switch]$Descubrir,
    [string]$Manifiesto
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'E2E.Comun.ps1')
$layout=Get-E2ELayout
Assert-E2EDeployment $layout
$repo=$layout.Root
$e2e=$layout.E2E
$env:MC360_E2E_PREPARE='0'
$env:MC360_CONCURRENCY_EXECUTE = '0'
$env:MC360_INTEGRATION_12C1 = '0'
$env:MC360_E2E_EXECUTE = '0'
$cli = Join-Path $e2e 'node_modules\@playwright\test\cli.js'
if (!(Test-Path -LiteralPath $cli)) { throw 'Instalar las dependencias E2E documentadas primero.' }
if ($Descubrir) {
    & $layout.Node $cli test --config (Join-Path $e2e 'playwright.config.ts') --list
    exit $LASTEXITCODE
}

if ($Manifiesto) { Set-E2EManifest -Manifiesto $Manifiesto }
foreach ($key in @('MC360_E2E_RUN_ID','MC360_E2E_CONNECTION','MC360_E2E_URL','MC360_E2E_CREDENTIALS')) {
    if (![Environment]::GetEnvironmentVariable($key)) { throw "Falta $key; no se prepara SQL automaticamente." }
}
if ($env:MC360_E2E_RUN_ID -cnotmatch '^[a-f0-9]{32}$') { throw 'GUID incorrecto' }
Assert-E2ECredentialAccess
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$allowed = @($identity.User.Value,'S-1-5-18','S-1-5-32-544')
$nonce = [guid]::NewGuid().ToString('N')
$output = if($layout.Deployed){Join-Path $layout.Results $nonce}else{Join-Path $layout.Results ($env:MC360_E2E_RUN_ID+'\'+$nonce)}
if(Test-Path -LiteralPath $output){throw 'Resultados ya existentes'}
$private=Join-Path $output 'auth'
New-Item -ItemType Directory -Path $private | Out-Null
$acl = New-Object Security.AccessControl.DirectorySecurity
$acl.SetAccessRuleProtection($true,$false)
foreach ($sid in $allowed) {
    $acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule(
        ([Security.Principal.SecurityIdentifier]$sid),'FullControl','ContainerInherit,ObjectInherit','None','Allow')))
}
Set-Acl -LiteralPath $private -AclObject $acl
# Output was created with the private child; retain evidence.
Set-Acl -LiteralPath $output -AclObject $acl
$env:MC360_E2E_OUTPUT=$output
$env:MC360_E2E_AUTH = $private
$cache=Join-Path $output 'temp'
New-Item -ItemType Directory -Path $cache | Out-Null
$oldTemp=$env:TEMP; $oldTmp=$env:TMP; $oldCache=$env:PWTEST_CACHE_DIR
$env:TEMP=$cache; $env:TMP=$cache; $env:PWTEST_CACHE_DIR=(Join-Path $cache 'playwright')
$env:MC360_E2E_NONCE = $nonce
try {
    & $layout.Node (Join-Path $e2e 'run.mjs') $Modo
    $result = $LASTEXITCODE
} finally {
    $env:TEMP=$oldTemp; $env:TMP=$oldTmp; $env:PWTEST_CACHE_DIR=$oldCache
    $env:MC360_E2E_EXECUTE = '0'
    $env:MC360_E2E_NONCE = $null
    $env:MC360_E2E_AUTH = $null
}
exit $result
