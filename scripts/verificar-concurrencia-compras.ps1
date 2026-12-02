<#
.SYNOPSIS
    Evidencia reproducible de concurrencia en el circuito de compras.

.DESCRIPTION
    Comprueba contra la aplicacion corriendo las dos garantias que el circuito de compras
    apoya en la transaccion Serializable, no en un indice unico:

      1. Numeracion correlativa: N creaciones simultaneas no repiten numero de orden.
      2. Sin movimientos duplicados: N confirmaciones simultaneas de la MISMA orden aplican
         el stock una sola vez, y dejan un unico lote y un unico movimiento.

    Cada corrida marca sus ordenes con un identificador propio y solo mide las suyas, para
    que la comprobacion no pueda darse por buena sin haber creado nada. Antes de medir
    verifica que la aplicacion escriba en la misma base que consulta el script.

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

# Identificador de esta corrida: va en las observaciones de cada orden que se cree, y es
# lo que permite medir SOLO lo de esta corrida.
$marca = [guid]::NewGuid().ToString('N').Substring(0, 8)

function Consulta([string]$sql) {
    return Invoke-Sqlcmd -ServerInstance $Servidor -Database $BaseDatos -Query $sql -ErrorAction Stop
}

# Dispara N POST identicos en paralelo y devuelve sus codigos.
function Disparar($cliente, [string]$url, [string]$cuerpo, [int]$n) {
    $tareas = 1..$n | ForEach-Object {
        $req = [System.Net.Http.HttpRequestMessage]::new('POST', $url)
        $req.Content = [System.Net.Http.StringContent]::new($cuerpo, [Text.Encoding]::UTF8, 'application/x-www-form-urlencoded')
        $cliente.SendAsync($req)
    }
    [System.Threading.Tasks.Task]::WaitAll($tareas)
    return $tareas | ForEach-Object { [int]$_.Result.StatusCode }
}

# Un POST que no termina donde se espera no puede pasar inadvertido. Las acciones del
# circuito redirigen (302) cuando hicieron lo suyo; un 200 es la vista de vuelta -- el
# formulario con un error, o la pantalla de login -- y un 500 es una excepcion.
function RespuestasEsperadas([int[]]$codigos, [int]$esperado, [string]$paso) {
    $inesperadas = $codigos | Where-Object { $_ -ne $esperado }
    if ($inesperadas) {
        throw "$paso devolvio $($inesperadas -join ', ') y se esperaba $esperado en las $($codigos.Count) respuestas. " +
              "Un 200 suele ser la vista con un error (o el login); un 500, una excepcion."
    }
}

# El cliente comparte el CookieContainer de la sesion: armar el header Cookie a mano no
# alcanza, la peticion termina en la pantalla de login. Y NO sigue redirecciones: si las
# siguiera, el codigo que se observa seria el 200 de la pantalla siguiente y un POST que
# no hizo nada quedaria indistinguible de uno que si.
function NuevoCliente($sesion) {
    $h = [System.Net.Http.HttpClientHandler]::new()
    $h.CookieContainer = $sesion.Cookies
    $h.UseCookies = $true
    $h.AllowAutoRedirect = $false
    return [System.Net.Http.HttpClient]::new($h)
}

function Postear($cliente, [string]$url, [string]$cuerpo) {
    $req = [System.Net.Http.HttpRequestMessage]::new('POST', $url)
    $req.Content = [System.Net.Http.StringContent]::new($cuerpo, [Text.Encoding]::UTF8, 'application/x-www-form-urlencoded')
    $r = $cliente.SendAsync($req).Result
    return [int]$r.StatusCode
}

function Token($sesion, [string]$ruta) {
    $p = Invoke-WebRequest -Uri "$BaseUrl$ruta" -WebSession $sesion -UseBasicParsing
    if ($p.Content -match 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') { return $Matches[1] }
    throw "No se encontro el token antiforgery en $ruta"
}

function CrearOrden($cliente, $sesion, [string]$observaciones) {
    $tok = Token $sesion '/OrdenCompra/Crear'
    $cuerpo = "proveedorId=$ProveedorId&tipoDocumento=0&observaciones=$observaciones" +
              "&__RequestVerificationToken=$([uri]::EscapeDataString($tok))"
    return Postear $cliente "$BaseUrl/OrdenCompra/Crear" $cuerpo
}

Write-Host "== Sesion (corrida $marca) =="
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
$cliente = NuevoCliente $sesion

# --- 0. La aplicacion escribe donde el script mide -----------------------------------
# Sin esto, apuntar el script a otra base da "sin duplicados" sobre una tabla que nadie
# toca: la comprobacion pasa justamente porque no midio nada.
Write-Host "`n== 0. La aplicacion escribe en la base que consulta el script =="
$sonda = "sonda-$marca"
$codigoSonda = CrearOrden $cliente $sesion $sonda
if ($codigoSonda -ne 302) { throw "la orden de sonda devolvio $codigoSonda y se esperaba 302 (redireccion al listado)" }
$vista = (Consulta "SELECT COUNT(*) AS n FROM OrdenesCompra WHERE Observaciones = '$sonda'").n
if ($vista -lt 1) {
    throw "la aplicacion no escribe en la base que consulta el script: la orden '$sonda' se creo por " +
          "$BaseUrl y no aparece en $Servidor/$BaseDatos. Revise la cadena de conexion de la aplicacion."
}
Write-Host "   la orden de sonda aparece en $Servidor/$BaseDatos"

# --- 1. Numeracion bajo creacion simultanea -----------------------------------------
Write-Host "`n== 1. $Simultaneas creaciones simultaneas =="
$etiqueta = "concurrencia-$marca"
$antes = (Consulta "SELECT COUNT(*) AS n FROM OrdenesCompra").n
$tok = Token $sesion '/OrdenCompra/Crear'
$cuerpo = "proveedorId=$ProveedorId&tipoDocumento=0&observaciones=$etiqueta&__RequestVerificationToken=$([uri]::EscapeDataString($tok))"

$codigos = Disparar $cliente "$BaseUrl/OrdenCompra/Crear" $cuerpo $Simultaneas
Write-Host "   respuestas    : $(($codigos | Group-Object | ForEach-Object { "$($_.Name) x$($_.Count)" }) -join ', ')"
RespuestasEsperadas $codigos 302 'La creacion simultanea'

# Lo de esta corrida, identificado por la etiqueta: sin ordenes nuevas no hay nada que
# comprobar, y declararlo "sin duplicados" seria un falso positivo.
$mias = Consulta @"
SELECT COUNT(*) AS creadas, COUNT(DISTINCT Numero) AS distintos, MIN(Id) AS primera, MAX(Id) AS ultima
  FROM OrdenesCompra WHERE Observaciones = '$etiqueta'
"@
$creadas = [int]$mias.creadas
if ($creadas -ne $Simultaneas) {
    throw "se esperaban $Simultaneas ordenes nuevas de esta corrida y hay $creadas. " +
          "Sin creaciones no hay concurrencia que medir."
}
$total = Consulta "SELECT COUNT(*) AS total, COUNT(DISTINCT Numero) AS distintos FROM OrdenesCompra"
Write-Host "   ordenes antes : $antes"
Write-Host "   creadas ahora : $creadas  (ids $($mias.primera)-$($mias.ultima))"
Write-Host "   numeros unicos: $($mias.distintos) de $creadas en esta corrida; $($total.distintos) de $($total.total) en la tabla"
$ok1 = ($mias.distintos -eq $creadas) -and ($total.distintos -eq $total.total) -and
       ($total.total -ge $antes + $Simultaneas)
Write-Host "   -> $(if ($ok1) { 'SIN DUPLICADOS' } else { 'FALLA: numeros repetidos' })"

# --- 2. Confirmacion simultanea de la misma orden -----------------------------------
Write-Host "`n== 2. $Simultaneas confirmaciones simultaneas de la MISMA orden =="
# Orden propia de esta corrida: reutilizar un borrador cualquiera puede tomar uno que ya
# tiene renglones y el conteo deja de significar lo que parece.
$suya = "confirmar-$marca"
if ((CrearOrden $cliente $sesion $suya) -ne 302) { throw "no se pudo crear la orden '$suya'" }
$orden = (Consulta "SELECT Id FROM OrdenesCompra WHERE Observaciones = '$suya'").Id
if (-not $orden) { throw "la orden '$suya' no aparece en la base" }
if ($orden -is [array]) { throw "hay mas de una orden '$suya': la corrida anterior no limpio" }

$tok = Token $sesion "/OrdenCompra/Detalle?id=$orden"
Invoke-WebRequest -Uri "$BaseUrl/OrdenCompra/AgregarItem" -Method Post -WebSession $sesion -UseBasicParsing `
    -Body @{ id = $orden; repuestoId = $RepuestoId; cantidad = $Cantidad; precioCompra = '1000'
             precioVenta = '0'; __RequestVerificationToken = $tok } | Out-Null

$renglon = (Consulta "SELECT ISNULL(SUM(Cantidad),0) AS n FROM OrdenCompraItems WHERE OrdenCompraId = $orden").n
if ($renglon -ne $Cantidad) { throw "La orden $orden quedo con $renglon unidades y se esperaban $Cantidad" }
$estadoPrevio = (Consulta "SELECT Estado FROM OrdenesCompra WHERE Id = $orden").Estado
if ($estadoPrevio -ne 0) { throw "La orden $orden no esta en borrador (Estado=$estadoPrevio)" }
Write-Host "   orden de prueba: $orden con $Cantidad unidades, en borrador"

$previo = Consulta @"
SELECT (SELECT StockActual FROM Repuestos WHERE Id = $RepuestoId) AS stock,
       (SELECT COUNT(*) FROM MovimientosStock)  AS movimientos,
       (SELECT COUNT(*) FROM LotesRepuesto)     AS lotes
"@
$tok = Token $sesion "/OrdenCompra/Detalle?id=$orden"
$cuerpo = "id=$orden&__RequestVerificationToken=$([uri]::EscapeDataString($tok))"
$codigos = Disparar $cliente "$BaseUrl/OrdenCompra/Confirmar" $cuerpo $Simultaneas
Write-Host "   respuestas  : $(($codigos | Group-Object | ForEach-Object { "$($_.Name) x$($_.Count)" }) -join ', ')"
RespuestasEsperadas $codigos 302 'La confirmacion simultanea'

$post = Consulta @"
SELECT (SELECT StockActual FROM Repuestos WHERE Id = $RepuestoId) AS stock,
       (SELECT COUNT(*) FROM MovimientosStock)  AS movimientos,
       (SELECT COUNT(*) FROM LotesRepuesto)     AS lotes,
       (SELECT Estado FROM OrdenesCompra WHERE Id = $orden) AS estado,
       (SELECT COUNT(*) FROM LotesRepuesto
         WHERE CodigoLote LIKE 'OC%-' + CAST($RepuestoId AS varchar(10))
           AND RepuestoId = $RepuestoId
           AND CodigoLote = 'OC' + (SELECT Numero FROM OrdenesCompra WHERE Id = $orden)
                                 + '-' + CAST($RepuestoId AS varchar(10))) AS lotesDeLaOrden
"@
Write-Host "   stock       : $($previo.stock) -> $($post.stock)  (esperado +$Cantidad)"
Write-Host "   movimientos : $($previo.movimientos) -> $($post.movimientos)  (esperado +1)"
Write-Host "   lotes       : $($previo.lotes) -> $($post.lotes)  (esperado +1)"
Write-Host "   lote de esta orden: $($post.lotesDeLaOrden)  (esperado 1)"
Write-Host "   estado orden: $($post.estado)  (1 = Confirmada)"
$ok2 = ($post.stock - $previo.stock -eq $Cantidad) -and
       ($post.movimientos - $previo.movimientos -eq 1) -and
       ($post.lotes - $previo.lotes -eq 1) -and ($post.lotesDeLaOrden -eq 1) -and ($post.estado -eq 1)
Write-Host "   -> $(if ($ok2) { 'SIN DUPLICACION' } else { 'FALLA: se aplico mas de una vez' })"

Write-Host "`n== Resultado: $(if ($ok1 -and $ok2) { 'OK' } else { 'CON FALLAS' }) (corrida $marca) =="
if (-not ($ok1 -and $ok2)) { exit 1 }
