param(
    [Parameter(Mandatory=$true)][string]$Manifiesto,
    [string]$ChromiumSource=(Join-Path $env:LOCALAPPDATA 'ms-playwright'),
    [switch]$ConfirmarDespliegue
)
$ErrorActionPreference='Stop'
if(!$ConfirmarDespliegue){throw 'Despliegue/ACL requiere autorizacion expresa. Sin cambios.'}
$operator=[Security.Principal.WindowsIdentity]::GetCurrent()
if($operator.Name -ine 'BOOK-JKTL5UI49E\cabra' -or
    !(New-Object Security.Principal.WindowsPrincipal($operator)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){
    throw 'Requiere operador cabra elevado'
}
. (Join-Path $PSScriptRoot 'E2E.Comun.ps1')
$repo=Split-Path -Parent $PSScriptRoot
$env:MC360_E2E_EXECUTE='0';$env:MC360_E2E_PREPARE='0'
$env:MC360_CONCURRENCY_EXECUTE='0';$env:MC360_INTEGRATION_12C1='0'
# Only read existing preparation, never call the SQL preparer.
Set-E2EManifest $Manifiesto
$run=$env:MC360_E2E_RUN_ID
$campaign=Join-Path $env:ProgramData ('MecaniCar360-E2E\'+$run)
if([IO.Path]::GetFullPath($Manifiesto) -ine (Join-Path $campaign 'prepared.json')){throw 'Manifiesto fuera de ProgramData autorizado'}
$runner=Get-E2ERunnerIdentity
$sid=([Security.Principal.NTAccount]$runner).Translate([Security.Principal.SecurityIdentifier]).Value
Assert-E2EReadOnlyAcl $campaign $sid
$originalManifestHash=(Get-FileHash -LiteralPath $Manifiesto -Algorithm SHA256).Hash
$originalCampaignAcl=(Get-Acl -LiteralPath $campaign).Sddl
$releaseId=[DateTime]::UtcNow.ToString('yyyyMMddHHmmssfffffff')
$releases=Join-Path $campaign 'releases'
$release=Join-Path $releases $releaseId
$resultsParent=Join-Path $campaign 'resultados'
$results=Join-Path $resultsParent $releaseId
$stage=Join-Path $repo ('artifacts\e2e-package\'+$releaseId)
foreach($p in @($release,$results,$stage)){if(Test-Path -LiteralPath $p){throw 'Destino ya existente. No sobrescribir.'}}
function Protect-NewDirectory([string]$Path,[bool]$Writable) {
    New-Item -ItemType Directory -Path $Path | Out-Null
    $before=(Get-Acl -LiteralPath $Path).Sddl
    $acl=New-Object Security.AccessControl.DirectorySecurity
    $acl.SetAccessRuleProtection($true,$false)
    $acl.SetOwner([Security.Principal.SecurityIdentifier]'S-1-5-32-544')
    foreach($id in @('S-1-5-18','S-1-5-32-544')){
        $acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule(([Security.Principal.SecurityIdentifier]$id),'FullControl','ContainerInherit,ObjectInherit','None','Allow')))
    }
    $rights=if($Writable){'Modify'}else{'ReadAndExecute'}
    $acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule(([Security.Principal.SecurityIdentifier]$sid),$rights,'ContainerInherit,ObjectInherit','None','Allow')))
    Set-Acl -LiteralPath $Path -AclObject $acl
    return [pscustomobject]@{Path=$Path;Before=$before;After=(Get-Acl -LiteralPath $Path).Sddl}
}
. (Join-Path $PSScriptRoot 'E2E.CopiaSegura.ps1')
try {
# Publish is local compilation only. No host startup, configuration secrets or SQL.
& dotnet publish (Join-Path $repo 'tests\MecaniCar360.E2EHost\MecaniCar360.E2EHost.csproj') -c CierreB --no-restore -p:UseAppHost=false -o $stage -v:q
if($LASTEXITCODE -ne 0){throw 'Publicacion fallida; no reintentar automaticamente'}
$aclEvidence=@()
if(!(Test-Path -LiteralPath $releases)){$aclEvidence+=Protect-NewDirectory $releases $false}
else{Assert-E2EReadOnlyAcl $releases $sid}
if(!(Test-Path -LiteralPath $resultsParent)){$aclEvidence+=Protect-NewDirectory $resultsParent $false}
else{Assert-E2EReadOnlyAcl $resultsParent $sid}
$aclEvidence+=Protect-NewDirectory $release $false
$aclEvidence+=Protect-NewDirectory $results $true
# Explicit allowlist: no appsettings, PDB, staticwebassets.runtime (source paths),
# User Secrets, source files, previous evidence or application data.
foreach($file in Get-ChildItem -LiteralPath $stage -File){
    if($file.Name -match '\.dll$|\.deps\.json$|\.runtimeconfig\.json$'){
        Copy-VerifiedFile $file.FullName (Join-Path $release ('host\'+$file.Name))
    }
}
if(Test-Path -LiteralPath (Join-Path $stage 'runtimes')){Copy-VerifiedTree (Join-Path $stage 'runtimes') (Join-Path $release 'host\runtimes')}
foreach($name in @('css','js','lib')){Copy-VerifiedTree (Join-Path $repo ('wwwroot\'+$name)) (Join-Path $release ('host\wwwroot\'+$name))}
Copy-VerifiedFile (Join-Path $repo 'wwwroot\favicon.ico') (Join-Path $release 'host\wwwroot\favicon.ico')
foreach($name in @('E2E.Comun.ps1','E2E.Despliegue.ps1','preflight-e2e.ps1','validar-e2e.ps1')){
    Copy-VerifiedFile (Join-Path $PSScriptRoot $name) (Join-Path $release ('scripts\'+$name))
}
$e2e=Join-Path $repo 'tests\e2e'
foreach($file in Get-ChildItem -LiteralPath $e2e -File){
    if($file.Extension -in @('.mjs','.ts') -or $file.Name -in @('package.json','package-lock.json')){
        Copy-VerifiedFile $file.FullName (Join-Path $release ('e2e\'+$file.Name))
    }
}
foreach($name in @('fixtures','specs')){Copy-VerifiedTree (Join-Path $e2e $name) (Join-Path $release ('e2e\'+$name))}
foreach($name in @('@playwright\test','playwright','playwright-core')){
    Copy-VerifiedTree (Join-Path $e2e ('node_modules\'+$name)) (Join-Path $release ('e2e\node_modules\'+$name))
}
Copy-VerifiedFile (Get-Command node -CommandType Application).Source (Join-Path $release 'runtime\node.exe')
$browsers=@(Get-ChildItem -LiteralPath $ChromiumSource -Directory | Where-Object{$_.Name -match '^(chromium|chromium_headless_shell|ffmpeg|winldd)-[0-9]+$'})
if(!$browsers.Count){throw 'No hay Chromium instalado para copiar; no se descarga'}
foreach($browser in $browsers){Copy-VerifiedTree $browser.FullName (Join-Path $release ('browsers\'+$browser.Name))}
$encoding=New-Object Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $release 'deployment.json'),(@{Version=1;RunId=$run;Release=$releaseId;PreparedManifestSha256=$originalManifestHash}|ConvertTo-Json),$encoding)
[IO.File]::WriteAllText((Join-Path $release 'acl-evidence.json'),($aclEvidence|ConvertTo-Json -Depth 5),$encoding)
& (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe') (Join-Path $release 'host\MecaniCar360.E2EHost.dll') --verify-package
if($LASTEXITCODE -ne 0){throw 'Paquete MVC incompleto; conservar y detenerse'}
$inventory=@(Get-E2EInventory $release)
[IO.File]::WriteAllText((Join-Path $release 'inventory.json'),(ConvertTo-Json -InputObject $inventory -Depth 5),$encoding)
Assert-E2EInventory $release
foreach($item in @(Get-Item -LiteralPath $release)+(Get-ChildItem -LiteralPath $release -Recurse -Force)){Assert-E2EReadOnlyAcl $item.FullName $sid}
if((Get-FileHash -LiteralPath $Manifiesto -Algorithm SHA256).Hash -ne $originalManifestHash -or
    (Get-Acl -LiteralPath $campaign).Sddl -ne $originalCampaignAcl){throw 'Manifiesto o ACL de campana cambiaron inesperadamente'}
$inventoryHash=(Get-FileHash -LiteralPath (Join-Path $release 'inventory.json') -Algorithm SHA256).Hash
$ready=@{RunId=$run;Release=$releaseId;InventorySha256=$inventoryHash;State='READY'}|ConvertTo-Json
$readyStream=[IO.File]::Open((Join-Path $release 'ready.json'),'CreateNew','Write','None')
try{$bytes=$encoding.GetBytes($ready);$readyStream.Write($bytes,0,$bytes.Length)}finally{$readyStream.Dispose()}
"DEPLOYMENT_OK; release=$release; results=$results; files=$($inventory.Count)"
"InventorySHA256=$((Get-FileHash -LiteralPath (Join-Path $release 'inventory.json') -Algorithm SHA256).Hash)"
'SQL y pruebas no ejecutados. Validar acceso efectivo desde MC360E2ERunner antes de preflight SQL.'
'Ante fallo conservar archivos y evidencias; no borrar ni reintentar automaticamente.'
} catch {
    if(Test-Path -LiteralPath $release){
        $failed=Join-Path $release 'failure.json'
        if(!(Test-Path -LiteralPath $failed)){
            try {
                $text=@{Release=$releaseId;State='FAILED';Error=$_.Exception.Message}|ConvertTo-Json
                [IO.File]::WriteAllText($failed,$text)
            } catch { }
        }
    }
    throw
}