if(-not ('E2ESafeCopy' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'E2E.SafeCopy.cs')
}
function Copy-VerifiedFile([string]$Source,[string]$Destination,[string]$SourceRoot=(Split-Path -Parent $Source)){
    $Source=[IO.Path]::GetFullPath($Source)
    $SourceRoot=[IO.Path]::GetFullPath($SourceRoot)
    [E2ESafeCopy]::Validate($SourceRoot,$Source,$true)
    if(Test-Path -LiteralPath $Destination){throw "Copia rechazaria sobrescritura: $Destination"}
    # Validate the existing ancestor before creating new destination directories.
    $ancestor=Split-Path -Parent ([IO.Path]::GetFullPath($Destination))
    while(!(Test-Path -LiteralPath $ancestor)){$ancestor=Split-Path -Parent $ancestor}
    [E2ESafeCopy]::Validate($ancestor,$ancestor,$false)
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $Destination))
    [E2ESafeCopy]::Copy($SourceRoot,$Source,$Destination)
}
function Copy-VerifiedTree([string]$Source,[string]$Destination){
    $Source=[IO.Path]::GetFullPath($Source).TrimEnd('\')
    # Bounded traversal, validates each entry before descent; never traverses .git.
    $files=[E2ESafeCopy]::Files($Source)
    foreach($file in $files){
        Copy-VerifiedFile $file (Join-Path $Destination $file.Substring($Source.Length+1)) $Source
    }
}