$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\..\..\scripts\E2E.Despliegue.ps1')
$root=Join-Path ([IO.Path]::GetTempPath()) ('mc360-inventory-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try {
    [IO.File]::WriteAllText((Join-Path $root 'one.txt'),'original')
    $inventory=@(Get-E2EInventory $root)
    $json=ConvertTo-Json -InputObject $inventory
    [IO.File]::WriteAllText((Join-Path $root 'inventory.json'),$json)
    Assert-E2EInventory $root
    function MustReject {
        $rejected=$false
        try{Assert-E2EInventory $root}catch{$rejected=$true}
        if(!$rejected){throw 'Expected rejection'}
    }
    [IO.File]::WriteAllText((Join-Path $root 'one.txt'),'modified');MustReject
    [IO.File]::WriteAllText((Join-Path $root 'one.txt'),'original')
    [IO.File]::WriteAllText((Join-Path $root 'extra.txt'),'extra');MustReject
    Remove-Item -LiteralPath (Join-Path $root 'extra.txt')
    [IO.File]::WriteAllText((Join-Path $root 'inventory.json'),(ConvertTo-Json -InputObject @($inventory[0],$inventory[0])));MustReject
    [IO.File]::WriteAllText((Join-Path $root 'inventory.json'),$json)
    Remove-Item -LiteralPath (Join-Path $root 'one.txt');MustReject
    'INVENTORY_REGRESSIONS_OK'
} finally {
    if([IO.Path]::GetFullPath((Split-Path -Parent $root)).TrimEnd('\') -ine [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -or
        (Split-Path -Leaf $root) -notmatch '^mc360-inventory-[a-f0-9]{32}$'){throw 'Unsafe temporary cleanup'}
    Remove-Item -LiteralPath $root -Recurse
}