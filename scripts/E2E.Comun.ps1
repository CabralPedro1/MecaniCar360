. (Join-Path $PSScriptRoot 'E2E.Despliegue.ps1')
# Identity is compiled into the trusted E2E host; never supplied through environment or manifest.
function Get-E2ERunnerIdentity {
    $layout=Get-E2ELayout; Assert-E2EDeployment $layout; $dll=$layout.Host
    if (!(Test-Path -LiteralPath $dll)) { throw 'Compilar el host E2E primero' }
    $value=@(& $layout.Dotnet $dll --runner-identity)
    if ($LASTEXITCODE -ne 0 -or $value.Count -ne 1 -or $value[0] -notmatch '^[A-Za-z0-9-]+\\[A-Za-z0-9]+$') {
        throw 'Identidad compilada E2E invalida'
    }
    return $value[0]
}
function Set-E2EManifest {
    param([Parameter(Mandatory=$true)][string]$Manifiesto)
    $m = Get-Content -LiteralPath $Manifiesto -Raw | ConvertFrom-Json
    if ($m.RunId -cnotmatch '^[a-f0-9]{32}$' -or $m.RunId -eq ('0'*32) -or
        $m.Database -cne ('MecaniCar360_E2E_' + $m.RunId) -or
        $m.Server -cne 'BOOK-JKTL5UI49E\CABRALPEDRO' -or $m.State -cne 'PREPARED' -or
        $m.Runner -ine (Get-E2ERunnerIdentity)) { throw 'Manifiesto E2E inesperado' }
    $expected = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent ([IO.Path]::GetFullPath($Manifiesto))) 'credentials.json'))
    if ([IO.Path]::GetFullPath($m.Credentials) -ine $expected) { throw 'Ruta de credenciales inesperada' }
    $layout=Get-E2ELayout
    if($layout.Deployed -and ($m.RunId -cne $layout.RunId -or
        [IO.Path]::GetFullPath($Manifiesto) -ine (Join-Path $layout.Campaign 'prepared.json'))) {
        throw 'El manifiesto no pertenece al despliegue'
    }
    $env:MC360_E2E_RUN_ID = $m.RunId
    $env:MC360_E2E_URL = $m.Url
    $env:MC360_E2E_CREDENTIALS = $expected
    $env:MC360_E2E_CONNECTION = 'Server=BOOK-JKTL5UI49E\CABRALPEDRO;Database=' + $m.Database + ';Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False'
}
function Assert-E2ECredentialAccess {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ($identity.Name -ine (Get-E2ERunnerIdentity)) { throw 'Usar la sesion Windows real de MC360E2ERunner' }
    if($identity.Groups.Value -contains 'S-1-5-32-544'){throw 'El ejecutor debe ser usuario Windows estandar'}
    $allowed = @($identity.User.Value,'S-1-5-18','S-1-5-32-544')
    $acl = Get-Acl -LiteralPath $env:MC360_E2E_CREDENTIALS
    foreach ($ace in $acl.Access) {
        $sid = $ace.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value
        if ($ace.AccessControlType -eq 'Allow' -and $sid -notin $allowed) { throw 'ACL de credenciales demasiado amplia' }
    }
    $stream = [IO.File]::Open($env:MC360_E2E_CREDENTIALS,'Open','Read','Read')
    $stream.Dispose() # No mostrar contenido.
}
