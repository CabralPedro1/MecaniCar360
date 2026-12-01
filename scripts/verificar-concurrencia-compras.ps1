<#
.SYNOPSIS
    Evidencia reproducible de concurrencia en el circuito de compras.

.DESCRIPTION
    Comprueba contra la aplicacion corriendo las dos garantias que el circuito de compras
    apoya en la transaccion Serializable, no en un indice unico:

      1. Numeracion correlativa: N creaciones simultaneas no repiten numero de orden.
      2. Sin movimientos duplicados: N confirmaciones simultaneas de la MISMA orden aplican
         el stock una sola vez, y dejan un unico lote y un unico movimiento.

    No toca nada mas: crea ordenes de compra en la base que se le indique. Pensado para una
    base de prueba, no para produccion.

.EXAMPLE
    ./scripts/verificar-concurrencia-compras.ps1 -BaseUrl http://localhost:5190 `
        -Usuario admin -Clave '<clave>' -Servidor '.\SQLEXPRESS' -BaseDatos MecaniCar360_Revision
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://localhost:5190',
    [Parameter(Mandatory)][string]$Usuario,
    [Parameter(Mandatory)][string]$Clave,
    [Parameter(Mandatory)][string]$Servidor,
    [Parameter(Mandatory)][string]$BaseDatos,
    [int]$Simultaneas = 8,
    [int]$ProveedorId = 1,
    [int]$RepuestoId = 1,
    [int]$Cantidad = 5
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell 5.1 no carga System.Net.Http por si solo.
Add-Type -AssemblyName System.Net.Http

function Consulta([string]$sql) {
    $r = Invoke-Sqlcmd -ServerInstance $Servidor -Database $BaseDatos -Query $sql -ErrorAction Stop
    return $r
}

# Dispara N POST identicos en paralelo y devuelve sus codigos. Un POST que falla no puede
# pasar inadvertido: por eso se devuelven los codigos y el llamador los muestra.
function Disparar($cliente, [string]$url, [string]$cuerpo, [int]$n) {
    $tareas = 1..$n | ForEach-Object {
        $req = [System.Net.Http.HttpRequestMessage]::new('POST', $url)
        $req.Content = [System.Net.Http.StringContent]::new($cuerpo, [Text.Encoding]::UTF8, 'application/x-www-form-urlencoded')
        $cliente.SendAsync($req)
    }
    [System.Threading.Tasks.Task]::WaitAll($tareas)
    return $tareas | ForEach-Object { [int]$_.Result.StatusCode }
}

# El cliente comparte el CookieContainer de la sesion: armar el header Cookie a mano no
# alcanza, la peticion termina en la pantalla de login.
function NuevoCliente($sesion) {
    $h = [System.Net.Http.HttpClientHandler]::new()
    $h.CookieContainer = $sesion.Cookies
    $h.UseCookies = $true
    return [System.Net.Http.HttpClient]::new($h)
}

function Token($sesion, [string]$ruta) {
    $p = Invoke-WebRequest -Uri "$BaseUrl$ruta" -WebSession $sesion -UseBasicParsing
    if ($p.Content -match 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') { return $Matches[1] }
    throw "No se encontro el token antiforgery en $ruta"
}

Write-Host "== Sesion =="
$sesion = $null
$t = Invoke-WebRequest -Uri "$BaseUrl/Account/Login" -SessionVariable sesion -UseBasicParsing
if ($t.Content -notmatch 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') { throw 'Login sin token' }
# El primer POST tras arrancar la aplicacion puede devolver 400 (antiforgery): se reintenta.
for ($i = 1; $i -le 3; $i++) {
    try {
        Invoke-WebRequest -Uri "$BaseUrl/Account/Login" -Method Post -WebSession $sesion -UseBasicParsing `
            -Body @{ username = $Usuario; password = $Clave; __RequestVerificationToken = $Matches[1] } | Out-Null
        break
    } catch { if ($i -eq 3) { throw } Start-Sleep -Milliseconds 500 }
}
Write-Host "   ok"

# --- 1. Numeracion bajo creacion simultanea -----------------------------------------
Write-Host "`n== 1. $Simultaneas creaciones simultaneas =="
$antes = (Consulta "SELECT COUNT(*) AS n FROM OrdenesCompra").n
$tok = Token $sesion '/OrdenCompra/Crear'
$cuerpo = "proveedorId=$ProveedorId&tipoDocumento=0&observaciones=concurrencia&__RequestVerificationToken=$([uri]::EscapeDataString($tok))"

$cliente = NuevoCliente $sesion
$codigos = Disparar $cliente "$BaseUrl/OrdenCompra/Crear" $cuerpo $Simultaneas
Write-Host "   respuestas    : $(($codigos | Group-Object | ForEach-Object { "$($_.Name) x$($_.Count)" }) -join ', ')"

$r = Consulta "SELECT COUNT(*) AS total, COUNT(DISTINCT Numero) AS distintos FROM OrdenesCompra"
Write-Host "   ordenes antes : $antes"
Write-Host "   ordenes ahora : $($r.total)"
Write-Host "   numeros unicos: $($r.distintos)"
$ok1 = ($r.total -eq $r.distintos)
Write-Host "   -> $(if ($ok1) { 'SIN DUPLICADOS' } else { 'FALLA: numeros repetidos' })"

# --- 2. Confirmacion simultanea de la misma orden -----------------------------------
Write-Host "`n== 2. $Simultaneas confirmaciones simultaneas de la MISMA orden =="
# Orden propia, recien creada: reutilizar un borrador cualquiera puede tomar uno que ya
# tiene renglones y el conteo deja de significar lo que parece.
$tok = Token $sesion '/OrdenCompra/Crear'
Invoke-WebRequest -Uri "$BaseUrl/OrdenCompra/Crear" -Method Post -WebSession $sesion -UseBasicParsing `
    -Body @{ proveedorId = $ProveedorId; tipoDocumento = 0; observaciones = 'concurrencia-confirmar'
             __RequestVerificationToken = $tok } | Out-Null
$orden = (Consulta "SELECT TOP 1 Id FROM OrdenesCompra WHERE Estado = 0 ORDER BY Id DESC").Id
if (-not $orden) { throw 'No se pudo crear la orden de prueba' }

$tok = Token $sesion "/OrdenCompra/Detalle?id=$orden"
Invoke-WebRequest -Uri "$BaseUrl/OrdenCompra/AgregarItem" -Method Post -WebSession $sesion -UseBasicParsing `
    -Body @{ id = $orden; repuestoId = $RepuestoId; cantidad = $Cantidad; precioCompra = '1000'
             precioVenta = '0'; __RequestVerificationToken = $tok } | Out-Null

$renglon = (Consulta "SELECT ISNULL(SUM(Cantidad),0) AS n FROM OrdenCompraItems WHERE OrdenCompraId = $orden").n
if ($renglon -ne $Cantidad) { throw "La orden $orden quedo con $renglon unidades y se esperaban $Cantidad" }
Write-Host "   orden de prueba: $orden con $Cantidad unidades"

$previo = Consulta @"
SELECT (SELECT StockActual FROM Repuestos WHERE Id = $RepuestoId) AS stock,
       (SELECT COUNT(*) FROM MovimientosStock)  AS movimientos,
       (SELECT COUNT(*) FROM LotesRepuesto)     AS lotes
"@
$tok = Token $sesion "/OrdenCompra/Detalle?id=$orden"
$cuerpo = "id=$orden&__RequestVerificationToken=$([uri]::EscapeDataString($tok))"
$codigos = Disparar $cliente "$BaseUrl/OrdenCompra/Confirmar" $cuerpo $Simultaneas
Write-Host "   respuestas  : $(($codigos | Group-Object | ForEach-Object { "$($_.Name) x$($_.Count)" }) -join ', ')"

$post = Consulta @"
SELECT (SELECT StockActual FROM Repuestos WHERE Id = $RepuestoId) AS stock,
       (SELECT COUNT(*) FROM MovimientosStock)  AS movimientos,
       (SELECT COUNT(*) FROM LotesRepuesto)     AS lotes,
       (SELECT Estado FROM OrdenesCompra WHERE Id = $orden) AS estado
"@
Write-Host "   stock       : $($previo.stock) -> $($post.stock)  (esperado +$Cantidad)"
Write-Host "   movimientos : $($previo.movimientos) -> $($post.movimientos)  (esperado +1)"
Write-Host "   lotes       : $($previo.lotes) -> $($post.lotes)  (esperado +1)"
Write-Host "   estado orden: $($post.estado)  (1 = Confirmada)"
$ok2 = ($post.stock - $previo.stock -eq $Cantidad) -and
       ($post.movimientos - $previo.movimientos -eq 1) -and
       ($post.lotes - $previo.lotes -eq 1) -and ($post.estado -eq 1)
Write-Host "   -> $(if ($ok2) { 'SIN DUPLICACION' } else { 'FALLA: se aplico mas de una vez' })"

Write-Host "`n== Resultado: $(if ($ok1 -and $ok2) { 'OK' } else { 'CON FALLAS' }) =="
if (-not ($ok1 -and $ok2)) { exit 1 }
