namespace MecaniCar360.Helpers;

/// <summary>
/// Denominaciones descriptivas de las patentes ("permisos específicos") para la interfaz. Es sólo presentación:
/// ninguna decisión de autorización usa estos textos; el código técnico de la patente sigue siendo el identificador.
/// </summary>
public static class NombresPermisos
{
    private static readonly Dictionary<string, string> Nombres = new(StringComparer.Ordinal)
    {
        ["AUDITORIA_VER"] = "Consultar la auditoría",
        ["CATEGORIA_CREAR"] = "Crear categorías de repuestos",
        ["CATEGORIA_DESACTIVAR"] = "Desactivar categorías de repuestos",
        ["CATEGORIA_MODIFICAR"] = "Modificar categorías de repuestos",
        ["CATEGORIA_VER"] = "Consultar categorías de repuestos",
        ["CLIENTE_CALIFICACION_CREAR"] = "Calificar el servicio recibido",
        ["CLIENTE_FACTURA_VER"] = "Consultar las propias facturas",
        ["CLIENTE_ORDEN_VER"] = "Consultar las propias órdenes de trabajo",
        ["CLIENTE_PRESUPUESTO_APROBAR"] = "Aprobar los propios presupuestos",
        ["CLIENTE_PRESUPUESTO_RECHAZAR"] = "Rechazar los propios presupuestos",
        ["CLIENTE_PRESUPUESTO_VER"] = "Consultar los propios presupuestos",
        ["CLIENTE_TURNO_CANCELAR"] = "Cancelar los propios turnos",
        ["CLIENTE_TURNO_CREAR"] = "Reservar turnos propios",
        ["CLIENTE_TURNO_VER"] = "Consultar los propios turnos",
        ["CLIENTE_VEHICULO_CREAR"] = "Registrar vehículos propios",
        ["CLIENTE_VEHICULO_VER"] = "Consultar los propios vehículos",
        ["COMPRA_ANULAR"] = "Anular compras de repuestos",
        ["COMPRA_CONFIRMAR"] = "Confirmar compras de repuestos",
        ["COMPRA_CREAR"] = "Registrar compras de repuestos",
        ["COMPRA_VER"] = "Consultar compras de repuestos",
        ["DASHBOARD_VER"] = "Ver el panel de inicio",
        ["DIAGNOSTICO_CREAR"] = "Registrar diagnósticos",
        ["DIAGNOSTICO_HISTORIAL"] = "Consultar el historial de diagnósticos",
        ["DIAGNOSTICO_MODIFICAR"] = "Modificar diagnósticos",
        ["DIAGNOSTICO_VER"] = "Consultar diagnósticos",
        ["EVIDENCIA_CREAR"] = "Cargar evidencias",
        ["EVIDENCIA_VER"] = "Consultar evidencias",
        ["FACTURA_ANULAR"] = "Anular facturas y pagos",
        ["FACTURA_CREAR"] = "Emitir facturas",
        ["FACTURA_VER"] = "Consultar facturas",
        ["GARANTIA_ANULAR"] = "Anular garantías",
        ["GARANTIA_CREAR"] = "Emitir garantías",
        ["GARANTIA_VER"] = "Consultar garantías",
        ["GARANTIA_VER_PROPIA"] = "Consultar las propias garantías",
        ["INGRESO_REGISTRAR"] = "Registrar recepción de vehículos",
        ["INGRESO_VER"] = "Consultar recepciones de vehículos",
        ["NEGOCIO_CONFIGURAR"] = "Configurar parámetros del negocio",
        ["NOTIFICACION_VER"] = "Consultar notificaciones",
        ["ORDEN_ASIGNAR_MECANICO"] = "Asignar mecánicos a órdenes de trabajo",
        ["ORDEN_CAMBIAR_ESTADO"] = "Cambiar el estado de órdenes de trabajo",
        ["ORDEN_CERRAR"] = "Cerrar órdenes de trabajo",
        ["ORDEN_ENTREGAR"] = "Entregar vehículos",
        ["ORDEN_FINALIZAR"] = "Finalizar reparaciones",
        ["ORDEN_MODIFICAR"] = "Gestionar el trabajo técnico de las órdenes",
        ["ORDEN_VER"] = "Consultar órdenes de trabajo",
        ["ORDEN_VER_DETALLE"] = "Consultar el detalle de órdenes de trabajo",
        ["PAGO_REGISTRAR"] = "Registrar pagos",
        ["PAGO_VER"] = "Consultar pagos",
        ["PERSONA_CREAR"] = "Crear personas",
        ["PERSONA_DESACTIVAR"] = "Desactivar personas",
        ["PERSONA_MODIFICAR"] = "Modificar datos de personas",
        ["PERSONA_VER"] = "Consultar personas",
        ["PRESUPUESTO_CREAR"] = "Elaborar presupuestos",
        ["PRESUPUESTO_ENVIAR"] = "Enviar presupuestos al cliente",
        ["PRESUPUESTO_MODIFICAR"] = "Modificar presupuestos",
        ["PRESUPUESTO_VER"] = "Consultar presupuestos",
        ["PROVEEDOR_CREAR"] = "Crear proveedores",
        ["PROVEEDOR_DESACTIVAR"] = "Desactivar proveedores",
        ["PROVEEDOR_MODIFICAR"] = "Modificar proveedores",
        ["PROVEEDOR_VER"] = "Consultar proveedores",
        ["REPORTES_VER"] = "Consultar reportes de gestión",
        ["ROL_CREAR"] = "Crear roles",
        ["ROL_DESACTIVAR"] = "Desactivar roles",
        ["ROL_MODIFICAR"] = "Asignar y modificar roles",
        ["ROL_VER"] = "Consultar roles",
        ["SEGURIDAD_ADMINISTRAR"] = "Consultar el catálogo de seguridad",
        ["STOCK_AJUSTE_REGISTRAR"] = "Registrar ajustes de stock",
        ["STOCK_CREAR"] = "Crear repuestos",
        ["STOCK_INGRESO_REGISTRAR"] = "Registrar ingresos de stock",
        ["STOCK_MODIFICAR"] = "Modificar repuestos",
        ["STOCK_MOVIMIENTO_VER"] = "Consultar movimientos de stock",
        ["STOCK_PROVEEDOR_MODIFICAR"] = "Administrar proveedores de repuestos",
        ["STOCK_SALIDA_REGISTRAR"] = "Registrar salidas de stock",
        ["STOCK_VER"] = "Consultar repuestos y existencias",
        ["TURNO_CANCELAR"] = "Cancelar turnos",
        ["TURNO_CREAR"] = "Reservar turnos",
        ["TURNO_MODIFICAR"] = "Modificar turnos",
        ["TURNO_VER"] = "Consultar turnos",
        ["USUARIO_CREAR"] = "Crear cuentas de usuario",
        ["USUARIO_DESACTIVAR"] = "Desactivar cuentas de usuario",
        ["USUARIO_MODIFICAR"] = "Modificar cuentas de usuario",
        ["USUARIO_PERMISOS_ADMINISTRAR"] = "Administrar permisos individuales",
        ["USUARIO_VER"] = "Consultar cuentas de usuario",
        ["VEHICULO_CREAR"] = "Registrar vehículos",
        ["VEHICULO_MODIFICAR"] = "Modificar vehículos",
        ["VEHICULO_VER"] = "Consultar vehículos",
    };

    private static readonly Dictionary<string, string> Modulos = new(StringComparer.Ordinal)
    {
        ["AUDITORIA"] = "Auditoría", ["CATEGORIA"] = "Categorías", ["CLIENTE"] = "Portal del cliente", ["COMPRA"] = "Compras",
        ["DASHBOARD"] = "Panel de inicio", ["DIAGNOSTICO"] = "Diagnósticos", ["EVIDENCIA"] = "Evidencias", ["FACTURA"] = "Facturación",
        ["GARANTIA"] = "Garantías", ["INGRESO"] = "Recepción", ["NEGOCIO"] = "Configuración", ["NOTIFICACION"] = "Notificaciones",
        ["ORDEN"] = "Órdenes de trabajo", ["PAGO"] = "Pagos", ["PERSONA"] = "Personas", ["PRESUPUESTO"] = "Presupuestos",
        ["PROVEEDOR"] = "Proveedores", ["REPORTES"] = "Reportes", ["ROL"] = "Roles", ["SEGURIDAD"] = "Seguridad",
        ["STOCK"] = "Stock", ["TURNO"] = "Turnos", ["USUARIO"] = "Usuarios", ["VEHICULO"] = "Vehículos",
    };

    /// <summary>Denominación descriptiva; si el código no está catalogado se muestra el propio código.</summary>
    public static string Nombre(string patente) => Nombres.TryGetValue(patente ?? "", out var n) ? n : patente ?? "";

    /// <summary>Denominación descriptiva del módulo a partir de su clave técnica (prefijo de la patente).</summary>
    public static string NombreModulo(string modulo) => Modulos.TryGetValue(modulo ?? "", out var n) ? n : modulo ?? "";

    public static string NombreRol(string rol) => rol switch
    {
        "MECANICO" => "Mecánico", "CAJA" => "Caja", "STOCK" => "Depósito", "ADMIN" => "Administrador", "CLIENTE" => "Cliente", _ => rol
    };

    /// <summary>Texto de una configuración (Heredar, Permitir, Denegar) para quien administra.</summary>
    public static string NombreConfiguracion(string accion) => accion switch
    {
        "Permitir" => "Concedido a la persona", "Denegar" => "Bloqueado", _ => "Según su rol"
    };

    /// <summary>Resumen de un área. permisos.js arma el mismo texto al cambiar una opción.</summary>
    public static string ResumenModulo(int permitidos, int total, int sinEfecto) =>
        $"{permitidos} de {total} permitidos" + (sinEfecto > 0 ? $" · {sinEfecto} sin efecto" : "");

    /// <summary>Acceso real de la persona antes y después de un cambio.</summary>
    public static string AccesoEfectivo(bool antes, bool despues) => antes == despues
        ? $"Acceso efectivo: sigue en {(antes ? "Sí" : "No")}"
        : $"Acceso efectivo: de {(antes ? "Sí" : "No")} a {(despues ? "Sí" : "No")}";

    public static IReadOnlyCollection<string> Catalogadas => Nombres.Keys;
}
