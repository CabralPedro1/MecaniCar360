# Verificaciones de ejecución — compras, concurrencia y transición de integridad

Evidencia de las pruebas que no puede cubrir la suite automatizada porque necesitan la
aplicación corriendo contra SQL Server. Cada una es reproducible: están el procedimiento, el
script y el resultado obtenido.

Corridas el **01/12/2026** sobre SQL Server Express, build de la rama
`funcionalidades-faltantes-y-vistas`.

---

## 1. Concurrencia en el circuito de compras

La numeración correlativa y la aplicación única del stock no se apoyan en un índice único:
las sostiene la transacción `Serializable` de `OrdenCompraService`. Eso sólo se comprueba
ejecutando.

**Cómo reproducirlo**, con la aplicación levantada:

```powershell
./scripts/verificar-concurrencia-compras.ps1 `
    -Usuario admin -Clave '<clave>' `
    -Servidor '.\SQLEXPRESS' -BaseDatos MecaniCar360_Revision
```

El script devuelve código de salida distinto de cero si alguna garantía no se cumple.

**Resultado:**

```
== 1. 8 creaciones simultaneas ==
   respuestas    : 200 x8
   ordenes antes : 17
   ordenes ahora : 25
   numeros unicos: 25
   -> SIN DUPLICADOS

== 2. 8 confirmaciones simultaneas de la MISMA orden ==
   orden de prueba: 26 con 5 unidades
   respuestas  : 200 x8
   stock       : 19 -> 24  (esperado +5)
   movimientos : 3 -> 4  (esperado +1)
   lotes       : 3 -> 4  (esperado +1)
   estado orden: 1  (1 = Confirmada)
   -> SIN DUPLICACION

== Resultado: OK ==
```

Ocho confirmaciones simultáneas de la misma orden de 5 unidades aplican el stock **una sola
vez** y dejan un único lote y un único movimiento.

---

## 2. Migración y transición sobre una base existente

Procedimiento completo de `docs/integridad-dvh-dvv.md`, «Transición de versión», sobre una
copia aislada con datos anteriores a esta versión y línea base válida.

**Escenario de partida.** Base creada desde las migraciones de `master`, con historia cargada
antes de la línea base —que es justamente para lo que sirve `inicializar`: adoptar una base que
ya tiene datos—: 2 personas, 1 usuario, 1 vehículo, 1 turno, 1 recepción, 1 orden de trabajo,
1 factura de $185.000 ya pagada, su pago, y 3 repuestos. Línea base de 12 entidades:
`INTEGRIDAD=Valida`.

**Paso 1 — aplicar las tres migraciones de la rama.**

```
Applying migration '20261127124611_CategoriasComprasDescuentosYNegocio'.
Applying migration '20261201013951_DatosHistoricosDeFacturasYPagos'.
Applying migration '20261201020604_RestringeBorradoEnCascadaDeCompras'.
```

**Paso 2 — verificar: el problema se reproduce.** Las tres entidades cuyas columnas cambiaron
quedan inválidas y las dos nuevas sin verificador vertical:

```
INTEGRIDAD=Comprometida
OrdenesCompra    | - | DVV_FALTANTE
OrdenCompraItems | - | DVV_FALTANTE
Facturas  | 3 | DVH_INVALIDO
Pagos     | 3 | DVH_INVALIDO
Repuestos | 1 | DVH_INVALIDO
Repuestos | 2 | DVH_INVALIDO
Repuestos | 3 | DVH_INVALIDO
```

**Paso 3 — los datos históricos, antes de transicionar.** La migración de datos hizo lo suyo y
nada más:

```
FACTURA  total=185000.00  subtotal=185000.00  descuento=0.00  tipo=0
PAGO     monto=185000.00  pagaCon=NULL  cambio=NULL
REPUESTO HIST-001 precio=4500.00  categoria=NULL
REPUESTO HIST-002 precio=2300.00  categoria=NULL
REPUESTO HIST-003 precio=18750.50 categoria=NULL
```

El subtotal se rellenó con el total, porque esa factura no tuvo descuento y es lo único que se
puede afirmar de ella. `PagaCon` y `Cambio` quedaron en **nulo**: un pago anterior a esta
versión no registra con cuánto se abonó, y un cero ahí sería información inventada.

**Paso 4 — transicionar y verificar.**

```
transicionar -> INTEGRIDAD=Valida
verificar    -> INTEGRIDAD=Valida
dvv=14  (eran 12)
FACTURA  total=185000.00 subtotal=185000.00 nro=FAC-20260311-HIST01
PAGO     monto=185000.00 pagaCon=NULL
REPUESTOS HIST-001:4500.00  HIST-002:2300.00  HIST-003:18750.50
personas=2 turnos=1 ordenes=1
```

Sin pérdida de información: los importes, los números y las fechas quedaron como estaban.

**El orden importa.** `DatosHistoricosDeFacturasYPagos` escribe en dos tablas protegidas, así
que la transición tiene que correr **después** de la última migración. Si se corriera en el
medio, la migración siguiente volvería a dejar la base comprometida.

---

## 3. La transición no sirve para ocultar una adulteración

Restaurando el estado previo a la transición y cambiando por SQL el total de la factura
histórica —de $185.000 a $1— sin tocar su DVH:

```
transicionar -> Operacion tecnica rechazada.
dvv=12  (la línea base vieja, intacta)
```

Aborta antes de escribir un solo verificador, porque el primer paso de la operación es
verificar toda la historia contra la definición **anterior** de las entidades. Esa definición
vive en `RegistroEntidadesProtegidas.TransicionCompras` y existe exactamente para esto.
