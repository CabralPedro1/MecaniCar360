function Get-E2ELayout {
    $root=Split-Path -Parent $PSScriptRoot
    $marker=Join-Path $root 'deployment.json'
    if (Test-Path -LiteralPath $marker) {
        $m=Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
        if ($m.Version -ne 1 -or $m.RunId -cnotmatch '^[a-f0-9]{32}$' -or
            $m.Release -cnotmatch '^[0-9]{21}$') { throw 'Marcador de despliegue invalido' }
        $campaign=Join-Path $env:ProgramData ('MecaniCar360-E2E\'+$m.RunId)
        $expected=Join-Path $campaign ('releases\'+$m.Release)
        if ([IO.Path]::GetFullPath($root) -ine [IO.Path]::GetFullPath($expected)) { throw 'Destino de despliegue incorrecto' }
        return [pscustomobject]@{Deployed=$true;Root=$root;RunId=$m.RunId;Campaign=$campaign;
            E2E=(Join-Path $root 'e2e');Host=(Join-Path $root 'host\MecaniCar360.E2EHost.dll');
            Content=(Join-Path $root 'host');Node=(Join-Path $root 'runtime\node.exe');
            Dotnet=(Join-Path $env:ProgramFiles 'dotnet\dotnet.exe');
            Browsers=(Join-Path $root 'browsers');Results=(Join-Path $campaign ('resultados\'+$m.Release))}
    }
    if ($root.StartsWith((Join-Path $env:ProgramData 'MecaniCar360-E2E'),[StringComparison]::OrdinalIgnoreCase)) {
        throw 'Falta marcador de despliegue; no se permite fallback'
    }
    return [pscustomobject]@{Deployed=$false;Root=$root;RunId=$null;Campaign=$null;
        E2E=(Join-Path $root 'tests\e2e');Host=(Join-Path $root 'tests\MecaniCar360.E2EHost\bin\CierreB\net8.0\MecaniCar360.E2EHost.dll');
        Content=$root;Node='node';Dotnet='dotnet';Browsers=$null;Results=(Join-Path $root 'artifacts\e2e')}
}
function Get-E2EInventory([string]$Root) {
    $base=[IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ((Get-Item -LiteralPath $base).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse point rechazado' }
    $items=@(Get-ChildItem -LiteralPath $base -Recurse -Force -ErrorAction Stop)
    if (@($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) { throw 'Reparse point rechazado' }
    @($items | Where-Object { !$_.PSIsContainer -and $_.FullName -ine (Join-Path $base 'inventory.json') -and $_.FullName -ine (Join-Path $base 'ready.json') } |
        ForEach-Object { [pscustomobject]@{Path=$_.FullName.Substring($base.Length+1).Replace('\','/');Length=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} } |
        Sort-Object Path)
}
function Assert-E2EInventory([string]$Root) {
    $expected=Get-Content -LiteralPath (Join-Path $Root 'inventory.json') -Raw | ConvertFrom-Json
    $expected=@($expected)
    $actual=@(Get-E2EInventory $Root)
    if (!$expected.Count -or $expected.Count -ne $actual.Count) { throw 'Inventario diferente' }
    $seen=@{}
    foreach($entry in $expected) {
        if ($entry.Path -notmatch '^[^:]+$' -or $entry.Path -match '(^|/)\.\.(/|$)' -or
            $entry.Path.StartsWith('/') -or $seen.ContainsKey($entry.Path)) { throw 'Ruta de inventario invalida/duplicada' }
        $seen[$entry.Path]=$entry
    }
    foreach($file in $actual) {
        $e=$seen[$file.Path]
        if (!$e -or $e.Path -cne $file.Path -or $e.Length -ne $file.Length -or $e.Sha256 -ine $file.Sha256) {
            throw 'Archivo modificado, agregado o faltante en despliegue'
        }
    }
}
function Assert-E2EReadOnlyAcl([string]$Path,[string]$RunnerSid) {
    if((Get-Item -LiteralPath $Path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point rechazado'}
    $allowed=@('S-1-5-18','S-1-5-32-544',$RunnerSid)
    $acl=Get-Acl -LiteralPath $Path
    $owner=$acl.GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($owner -eq $RunnerSid) { throw 'El ejecutor no puede ser propietario del codigo' }
    $write=[Security.AccessControl.FileSystemRights]::Write -bor
        [Security.AccessControl.FileSystemRights]::Delete -bor
        [Security.AccessControl.FileSystemRights]::DeleteSubdirectoriesAndFiles -bor
        [Security.AccessControl.FileSystemRights]::ChangePermissions -bor
        [Security.AccessControl.FileSystemRights]::TakeOwnership
    foreach($ace in $acl.Access) {
        if($ace.AccessControlType -ne 'Allow'){continue}
        $sid=$ace.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value
        if($sid -notin $allowed -or ($sid -eq $RunnerSid -and ($ace.FileSystemRights -band $write))) {
            throw 'ACL permite modificar codigo o acceso general inesperado'
        }
    }
}
function Assert-E2EDeployment($Layout) {
    if(!$Layout.Deployed){return}
    $readyPath=Join-Path $Layout.Root 'ready.json'
    if(!(Test-Path -LiteralPath $readyPath) -or (Test-Path -LiteralPath (Join-Path $Layout.Root 'failure.json'))){
        throw 'Release incompleta o fallida: no reutilizar'
    }
    $ready=Get-Content -LiteralPath $readyPath -Raw|ConvertFrom-Json
    if($ready.State -cne 'READY' -or $ready.RunId -cne $Layout.RunId -or
       $ready.Release -cne (Split-Path -Leaf $Layout.Root) -or
       $ready.InventorySha256 -ine (Get-FileHash -LiteralPath (Join-Path $Layout.Root 'inventory.json') -Algorithm SHA256).Hash){
        throw 'Sello final de despliegue invalido'
    }
    Assert-E2EInventory $Layout.Root
    $marker=Get-Content -LiteralPath (Join-Path $Layout.Root 'deployment.json') -Raw | ConvertFrom-Json
    if((Get-FileHash -LiteralPath (Join-Path $Layout.Campaign 'prepared.json') -Algorithm SHA256).Hash -ine $marker.PreparedManifestSha256){
        throw 'Manifiesto de preparacion diferente'
    }
    $sid=([Security.Principal.NTAccount]'BOOK-JKTL5UI49E\MC360E2ERunner').Translate([Security.Principal.SecurityIdentifier]).Value
    # Ancestors cannot permit deleting/replacing the protected release.
    Assert-E2EReadOnlyAcl $Layout.Campaign $sid
    Assert-E2EReadOnlyAcl (Split-Path -Parent $Layout.Root) $sid
    Assert-E2EReadOnlyAcl $Layout.Root $sid
    foreach($item in Get-ChildItem -LiteralPath $Layout.Root -Recurse -Force) { Assert-E2EReadOnlyAcl $item.FullName $sid }
    if(!(Test-Path -LiteralPath $Layout.Results -PathType Container)) { throw 'Falta carpeta resultados' }
    if(!(Test-Path -LiteralPath $Layout.Dotnet -PathType Leaf)) { throw 'Falta runtime .NET instalado para el equipo' }
    $env:PLAYWRIGHT_BROWSERS_PATH=$Layout.Browsers
    $env:MC360_E2E_CONTENT_ROOT=$Layout.Content
    $env:MC360_E2E_HOST_DLL=$Layout.Host
    $env:MC360_E2E_DOTNET=$Layout.Dotnet
}