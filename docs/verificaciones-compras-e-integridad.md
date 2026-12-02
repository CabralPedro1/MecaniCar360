# Verificaciones de ejecución — compras, concurrencia y transición de integridad

Evidencia de las pruebas que no puede cubrir la suite automatizada porque necesitan la
aplicación corriendo contra SQL Server. Cada una es reproducible: están el procedimiento, el
script y el resultado obtenido.

Corridas sobre SQL Server Express, build de la rama `funcionalidades-faltantes-y-vistas`.
Las secciones 2 y 3 son del **01/12/2026**; las 1, 4 y 5 se rehicieron el **02/12/2026** con
las correcciones de la segunda revisión.

---

## 1. Concurrencia en el circuito de compras

La numeración correlativa y la aplicación única del stock no se apoyan en un índice único:
las sostiene la transacción `Serializable` de `OrdenCompraService`. Eso sólo se comprueba
ejecutando.

**Qué hace falta.** La aplicación levantada y un usuario con las patentes `COMPRA_*`: las
tiene el rol `STOCK` (por la familia `COMPRAS`, anidada en `STOCK`) y, por supuesto, `ADMIN`.

```powershell
./scripts/verificar-concurrencia-compras.ps1 `
    -Usuario <usuario> -Clave '<clave>' `
    -Servidor '.\SQLEXPRESS' -BaseDatos MecaniCar360_Revision
```

Cada corrida se marca con un identificador propio y **sólo mide las órdenes que ella creó**.
Devuelve código de salida distinto de cero si alguna garantía no se cumple.

**Resultado:**

```
== 0. La aplicacion escribe en la base que consulta el script ==
   la orden de sonda aparece en .\SQLEXPRESS/MecaniCar360_Revision

== 1. 8 creaciones simultaneas ==
   respuestas    : 302 x8
   ordenes antes : 37
   creadas ahora : 8  (ids 38-45)
   numeros unicos: 8 de 8 en esta corrida; 45 de 45 en la tabla
   -> SIN DUPLICADOS

== 2. 8 confirmaciones simultaneas de la MISMA orden ==
   orden de prueba: 46 con 5 unidades, en borrador
   respuestas  : 302 x8
   stock       : 39 -> 44  (esperado +5)
   movimientos : 7 -> 8  (esperado +1)
   lotes       : 7 -> 8  (esperado +1)
   lote de esta orden: 1  (esperado 1)
   estado orden: 1  (1 = Confirmada)
   -> SIN DUPLICACION

== Resultado: OK (corrida 59a99c06) ==
```

Ocho confirmaciones simultáneas de la misma orden de 5 unidades aplican el stock **una sola
vez** y dejan un único lote y un único movimiento, y ese lote es el de esta orden.

### 1.b La versión anterior del script podía dar verde sin haber creado nada

El script original comprobaba que los números de orden no se repitieran, pero no que se
hubieran creado órdenes; imprimía los códigos de respuesta sin exigirlos; y no verificaba que
la aplicación escribiera en la base que él consulta. Las tres cosas juntas lo hacían pasar
cuando no había medido nada. Corrido con un proveedor inexistente —ninguna creación tiene
éxito— devolvía:

```
== 1. 8 creaciones simultaneas ==
   respuestas    : 200 x8
   ordenes antes : 36
   ordenes ahora : 36
   numeros unicos: 36
   -> SIN DUPLICADOS
...
== Resultado: OK ==          (codigo de salida 0)
```

Los `200` son la vista del formulario con el error, no una redirección: el `HttpClient` seguía
las redirecciones y el script no miraba el código. La versión corregida, con exactamente el
mismo comando, se detiene en el paso 0:

```
la orden de sonda devolvio 200 y se esperaba 302 (redireccion al listado)
                             (codigo de salida 1)
```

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

---

## 4. El vínculo proveedor-repuesto dado de baja frena la confirmación

Desvincular un proveedor de un repuesto es una decisión comercial: deja la relación inactiva
con su `FechaBaja` y le quita el `Principal`, y se revierte sólo desde la pantalla del
repuesto, que lo audita. La confirmación de una compra creaba o reutilizaba esa relación sin
mirar si estaba activa, así que entraba stock por una relación ya cerrada.

**Procedimiento**, con la aplicación levantada: armar una orden en borrador con el repuesto,
desvincular el proveedor desde `Stock > Repuesto > Proveedores`, confirmar, reactivar la
relación desde la misma pantalla y confirmar de nuevo.

**Resultado:**

```
orden 48 en borrador con 3 unidades del repuesto 1
relacion 1 -> Activo=False  FechaBaja=12/02/2026 14:24:21
mensaje     : desvinculada. Reactívela desde el repuesto antes de confirmar la compra.
estado orden: 0  (0 = sigue en Borrador)
stock       : 47 -> 47
lotes       : 9 -> 9
movimientos : 9 -> 9
reactivada  : Activo=True
tras reactivar -> estado=1 (1 = Confirmada)  stock=47 -> 50 (esperado +3)
```

Con la relación de baja la confirmación se rechaza con un mensaje, la orden queda en borrador
y no se mueve ni una existencia; reactivada por donde corresponde, la misma orden confirma y
aplica las 3 unidades.

---

## 5. El circuito completo de facturación

Presupuesto aprobado → reparación → factura → pago → entrega → garantía, en dos escenarios
—factura cobrada y factura bonificada al 100 %— más los rechazos de las validaciones nuevas.

A diferencia de las secciones anteriores, esto **sí** es una prueba de la suite:
`FacturacionCircuitoSqlIntegrationTests`. No corre sola; pide habilitación explícita y una
base dedicada, porque escribe y borra:

```bash
MC360_CIRCUITO=1 \
MC360_CIRCUITO_CONNECTION="Server=.\SQLEXPRESS;Database=MecaniCar360_Revision;Trusted_Connection=True;TrustServerCertificate=True;" \
dotnet test tests/MecaniCar360.Tests/MecaniCar360.Tests.csproj --filter FullyQualifiedName~FacturacionCircuito
```

Levanta la aplicación real con `Program.CrearAplicacion` —los mismos servicios, la misma capa
de integridad— sin servir HTTP, y recorre el circuito llamando a los servicios con el actor de
cada paso: el administrador opera, y **el cliente aprueba su presupuesto con su propia
cuenta**, que la prueba crea, invita y activa (el token de activación se captura en memoria,
nunca sale por SMTP). Al terminar borra por EF todo lo que creó y vuelve a verificar la
integridad.

**Resultado:** 1 prueba, 0 fallas, 7 s. Los pasos que deja en la salida:

```
ok    la integridad de la base es valida ANTES de empezar
ok    alta del mecanico con rol MECANICO
ok    el cliente activo su cuenta
ok    el cliente queda habilitado para decidir presupuestos
ok    [COB] ingreso registrado y orden creada
ok    [COB] mecanico asignado a la orden
ok    [COB] diagnostico registrado
ok    el CLIENTE aprobo la version #1 por 35,000.50
ok    [COB] orden finalizada
ok    [COB] factura emitida
ok    pago en efectivo de 35,000.50 abonando 36,000.00
ok    el vuelto guardado es exacto: 999.50
ok    la factura queda Pagada
ok    [cobrada] vehiculo entregado
ok    [cobrada] garantia creada sobre la reparacion
ok    la bonificacion del 100 % deja subtotal 35,000.50, descuento 35,000.50 y total 0.00
ok    el valor de descuento guardado es el que se aplico (100)
ok    la factura sin saldo nace Pagada, sin registrar pago
ok    y sin ningun pago asociado
ok    [bonificada al 100 %] vehiculo entregado
ok    [bonificada al 100 %] garantia creada sobre la reparacion
ok    [rechazos] un descuento del 100,01 % no se emite
ok    [rechazos] un porcentaje con tres decimales no se emite (la columna guarda dos)
ok    [rechazos] un descuento fijo con tres decimales no se emite
ok    [rechazos] un descuento fijo mayor al subtotal no se emite recortado
ok    [rechazos] un tipo de descuento fuera del enum da mensaje, no excepcion
ok    [rechazos] un descuento que no entra en decimal(18,2) da mensaje, no desborde de SQL
ok    [rechazos] un "paga con" de tres decimales no se registra
ok    [rechazos] un "paga con" fuera de la columna tampoco
ok    [rechazos] y el vehiculo no se entrega con saldo pendiente
ok    la integridad sigue valida al terminar el recorrido
ok    los datos de prueba se borraron por EF
ok    la integridad es valida DESPUES de borrar los datos de prueba
```

La garantía sobre la factura bonificada al 100 % es la que antes no se podía crear: la
condición exigía importe mayor que cero.

**Un detalle del entorno.** La prueba abre la grilla de recepción (una franja de un minuto,
ocho turnos) para no depender de la hora en que se la corre ni del cupo que consumió el
escenario anterior. La agenda real tiene sus propias pruebas: `CuposRecepcionTests` y
`HorariosRecepcionTests`.
