$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\..\..\scripts\E2E.CopiaSegura.ps1')
. (Join-Path $PSScriptRoot '..\..\..\scripts\E2E.Despliegue.ps1')
$root=Join-Path ([IO.Path]::GetTempPath()) ('mc360-safecopy-'+[guid]::NewGuid().ToString('N'))
$source=Join-Path $root 'source'
$outside=Join-Path $root 'outside'
$destination=Join-Path $root 'destination'
$link=Join-Path $source 'redirect'
$git=Join-Path $source '.git'
[void][IO.Directory]::CreateDirectory($source)
[void][IO.Directory]::CreateDirectory($outside)
function MustReject($action,$expected){
    $rejected=$false
    try{& $action}catch{
        if($_.Exception.Message -notlike "*$expected*"){throw}
        $rejected=$true
    }
    if(!$rejected){throw 'Expected rejection'}
}
try{
    [IO.File]::WriteAllText((Join-Path $source 'file.txt'),'synthetic')
    [IO.File]::WriteAllText((Join-Path $outside 'private.txt'),'do-not-copy')
    Copy-VerifiedTree $source $destination
    if([IO.File]::ReadAllText((Join-Path $destination 'file.txt')) -ne 'synthetic'){throw 'Copy failed'}
    if([E2ESafeCopy]::Tag((Join-Path $destination 'file.txt')) -ne 0){throw 'Reparse copied'}
    MustReject {Copy-VerifiedTree $source $destination} 'sobrescritura'
    MustReject {[E2ESafeCopy]::Validate($source,(Join-Path $outside 'private.txt'),$true)} 'fuera de raiz'
    # All sixteen documented Cloud Files tags are accepted; other tags fail closed.
    for($i=0;$i -lt 16;$i++){
        $tag=[Convert]::ToUInt32('9000001A',16)+[uint32]($i*4096)
        if(![E2ESafeCopy]::AllowedTag($tag)){throw 'Cloud tag rejected'}
    }
    foreach($tag in @('A0000003','A000000C','8000001B','9001001A')){
        if([E2ESafeCopy]::AllowedTag([Convert]::ToUInt32($tag,16))){throw 'Unexpected tag allowed'}
    }
    New-Item -ItemType Junction -Path $link -Target $outside | Out-Null
    MustReject {[E2ESafeCopy]::Files($source)} 'redirect'
    MustReject {[E2ESafeCopy]::Files($link)} 'Origen rechazado'
    [IO.Directory]::Delete($link)
    New-Item -ItemType Junction -Path $git -Target $outside | Out-Null
    $files=@([E2ESafeCopy]::Files($source))
    if($files.Count -ne 1 -or $files[0] -notlike '*file.txt'){throw '.git was traversed'}
    [IO.Directory]::Delete($git)
    # Real OneDrive source, readonly; destination only in this private temporary fixture.
    $repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
    Copy-VerifiedFile (Join-Path $repo 'wwwroot\favicon.ico') (Join-Path $root 'cloud-copy.ico') (Join-Path $repo 'wwwroot')
    if((Get-FileHash -LiteralPath (Join-Path $repo 'wwwroot\favicon.ico')).Hash -ne
       (Get-FileHash -LiteralPath (Join-Path $root 'cloud-copy.ico')).Hash){throw 'Cloud copy differs'}
    # Partial release is rejected before any identity/ACL/SQL work.
    $layout=[pscustomobject]@{Deployed=$true;Root=$destination;RunId=('a'*32)}
    MustReject {Assert-E2EDeployment $layout} 'Release incompleta'
    'SAFE_COPY_REGRESSIONS_OK'
}finally{
    if([IO.Path]::GetFullPath((Split-Path -Parent $root)).TrimEnd('\') -ine [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -or
       (Split-Path -Leaf $root) -notmatch '^mc360-safecopy-[a-f0-9]{32}$'){throw 'Unsafe cleanup'}
    foreach($junction in @($link,$git)){if(Test-Path -LiteralPath $junction){[IO.Directory]::Delete($junction)}}
    Remove-Item -LiteralPath $root -Recurse
}