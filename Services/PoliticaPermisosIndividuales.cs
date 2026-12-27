using System.Text;
using System.Text.RegularExpressions;
using MecaniCar360.Models;

namespace MecaniCar360.Services;

public enum CategoriaPatente
{
    /// <summary>Operativa: se hereda por rol; denegable si no es inerte.</summary>
    Operativa,
    /// <summary>Operativa con alcance acotado por rol efectivo (p. ej. CAJA sólo sobre clientes).</summary>
    OperativaAcotada,
    /// <summary>Administrativa: nunca concedible individualmente.</summary>
    Administrativa,
    /// <summary>Reservada a ADMIN (sin familia): ni concedible ni denegable.</summary>
    Reservada,
    /// <summary>Exclusiva de CLIENTE: fuera de la personalización individual.</summary>
    Cliente
}

/// <param name="Denegable">La excepción "Denegar" tiene efecto real sobre una operación autorizada por rol.</param>
/// <param name="ConcedibleA">Roles operativos destino de una concesión (vacío = no concedible).</param>
/// <param name="Inerte">Motivo por el que la patente, aun heredada, no concede ninguna operación (compuerta ADMIN efectivo).</param>
/// <param name="Requiere">Patentes de las que depende el uso práctico (advertencia de la interfaz, no sustituye la autorización).</param>
public sealed record ClasePatente(
    CategoriaPatente Categoria,
    bool Denegable,
    IReadOnlyList<string> ConcedibleA,
    string? Inerte,
    IReadOnlyList<string> Requiere);

/// <summary>
/// Clasificación cerrada del catálogo para las excepciones individuales. Única fuente de verdad: la interfaz
/// la usa para ofrecer opciones y el servidor para validar (y el resolutor para revalidar concesiones).
/// Una patente NO clasificada no es concedible ni denegable. Sólo reglas de clasificación: no autoriza nada por sí misma.
/// </summary>
public static class PoliticaPermisosIndividuales
{
    public const string PatenteAdministracion = "USUARIO_PERMISOS_ADMINISTRAR";
    public const int MotivoMinimo = 10;
    public const int MotivoMaximo = 250;
    public const int MaximoCambiosPorLote = 50;

    private static readonly Dictionary<string, ClasePatente> Clases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AUDITORIA_VER"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CATEGORIA_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CATEGORIA_DESACTIVAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CATEGORIA_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CATEGORIA_VER"] = new(CategoriaPatente.Operativa, true, new[] { "CAJA", "MECANICO" }, null, Array.Empty<string>()),
        ["CLIENTE_CALIFICACION_CREAR"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_FACTURA_VER"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_ORDEN_VER"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_PRESUPUESTO_APROBAR"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_PRESUPUESTO_RECHAZAR"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_PRESUPUESTO_VER"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_TURNO_CANCELAR"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_TURNO_CREAR"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_TURNO_VER"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_VEHICULO_CREAR"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["CLIENTE_VEHICULO_VER"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["COMPRA_ANULAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["COMPRA_CONFIRMAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["COMPRA_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["COMPRA_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["DASHBOARD_VER"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["DIAGNOSTICO_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["DIAGNOSTICO_HISTORIAL"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["DIAGNOSTICO_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["DIAGNOSTICO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["EVIDENCIA_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["EVIDENCIA_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["FACTURA_ANULAR"] = new(CategoriaPatente.Reservada, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["FACTURA_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["FACTURA_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["GARANTIA_ANULAR"] = new(CategoriaPatente.Reservada, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["GARANTIA_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["GARANTIA_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["GARANTIA_VER_PROPIA"] = new(CategoriaPatente.Cliente, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["INGRESO_REGISTRAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["INGRESO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["NEGOCIO_CONFIGURAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["NOTIFICACION_VER"] = new(CategoriaPatente.Operativa, true, new[] { "CAJA", "MECANICO", "STOCK" }, null, Array.Empty<string>()),
        ["ORDEN_ASIGNAR_MECANICO"] = new(CategoriaPatente.Reservada, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ORDEN_CAMBIAR_ESTADO"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ORDEN_CERRAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ORDEN_ENTREGAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ORDEN_FINALIZAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ORDEN_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ORDEN_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "ORDEN_VER_DETALLE" }),
        ["ORDEN_VER_DETALLE"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "ORDEN_VER" }),
        ["PAGO_REGISTRAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PAGO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PERSONA_CREAR"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PERSONA_DESACTIVAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), "Activar/desactivar personas exige ADMIN efectivo (PersonaController / PersonaService).", Array.Empty<string>()),
        ["PERSONA_MODIFICAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), "La edición de personas exige ADMIN efectivo (PersonaController / PersonaService).", Array.Empty<string>()),
        ["PERSONA_VER"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PRESUPUESTO_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PRESUPUESTO_ENVIAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PRESUPUESTO_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PRESUPUESTO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PROVEEDOR_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PROVEEDOR_DESACTIVAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PROVEEDOR_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["PROVEEDOR_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["REPORTES_VER"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ROL_CREAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ROL_DESACTIVAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ROL_MODIFICAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["ROL_VER"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["SEGURIDAD_ADMINISTRAR"] = new(CategoriaPatente.Reservada, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["STOCK_AJUSTE_REGISTRAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "STOCK_VER", "PROVEEDOR_VER" }),
        ["STOCK_CREAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), "La acción exige ADMIN efectivo (StockController.Crear / StockService.CrearRepuestoAsync).", Array.Empty<string>()),
        ["STOCK_INGRESO_REGISTRAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "STOCK_VER", "PROVEEDOR_VER" }),
        ["STOCK_MODIFICAR"] = new(CategoriaPatente.Administrativa, false, Array.Empty<string>(), "La edición de repuestos, el estado y las compatibilidades exigen ADMIN efectivo.", Array.Empty<string>()),
        ["STOCK_MOVIMIENTO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "STOCK_VER", "PROVEEDOR_VER" }),
        ["STOCK_PROVEEDOR_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "STOCK_VER", "PROVEEDOR_VER" }),
        ["STOCK_SALIDA_REGISTRAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, new[] { "STOCK_VER", "PROVEEDOR_VER" }),
        ["STOCK_VER"] = new(CategoriaPatente.Operativa, true, new[] { "CAJA" }, null, Array.Empty<string>()),
        ["TURNO_CANCELAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["TURNO_CREAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["TURNO_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["TURNO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["USUARIO_CREAR"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, new[] { "PERSONA_VER" }),
        ["USUARIO_DESACTIVAR"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["USUARIO_MODIFICAR"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["USUARIO_PERMISOS_ADMINISTRAR"] = new(CategoriaPatente.Reservada, false, Array.Empty<string>(), null, Array.Empty<string>()),
        ["USUARIO_VER"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, new[] { "PERSONA_VER" }),
        ["VEHICULO_CREAR"] = new(CategoriaPatente.OperativaAcotada, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["VEHICULO_MODIFICAR"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
        ["VEHICULO_VER"] = new(CategoriaPatente.Operativa, true, Array.Empty<string>(), null, Array.Empty<string>()),
    };

    public static IReadOnlyCollection<string> Clasificadas => Clases.Keys;

    public static ClasePatente? Clase(string patente) => Clases.TryGetValue(patente ?? "", out var c) ? c : null;

    /// <summary>Un rol es operativo si es interno, no es ADMIN y no es un rol de cliente.</summary>
    public static bool EsRolOperativo(string rolNombre, bool esRolCliente) =>
        !esRolCliente && RolesSistema.Internos.Contains(rolNombre, StringComparer.OrdinalIgnoreCase) &&
        !string.Equals(rolNombre, RolesSistema.ADMIN, StringComparison.OrdinalIgnoreCase);

    /// <summary>Módulo de presentación para filtros (prefijo de la patente; las de CLIENTE se agrupan).</summary>
    public static string Modulo(string patente)
    {
        if (patente.StartsWith("GARANTIA_VER_PROPIA", StringComparison.Ordinal)) return "CLIENTE";
        var i = patente.IndexOf('_');
        return i > 0 ? patente[..i] : patente;
    }

    /// <summary>Motivo de rechazo de una CONCESIÓN, o null si es admisible.</summary>
    public static string? MotivoNoConcedible(string patente, IReadOnlyCollection<string> rolesOperativosVigentes, IReadOnlySet<string> heredadas)
    {
        var c = Clase(patente);
        if (c == null) return "El permiso específico no está clasificado: no es concedible.";
        if (c.Categoria is CategoriaPatente.Administrativa or CategoriaPatente.Reservada or CategoriaPatente.Cliente)
            return "Es un permiso específico administrativo, reservado o de CLIENTE: no se concede individualmente.";
        if (c.Inerte != null) return "El permiso específico no produciría ninguna autorización real: " + c.Inerte;
        if (c.ConcedibleA.Count == 0) return "El permiso específico no figura entre las concesiones individuales permitidas.";
        if (heredadas.Contains(patente)) return "El permiso específico ya se hereda por los roles vigentes.";
        if (!rolesOperativosVigentes.Any(r => c.ConcedibleA.Contains(r, StringComparer.OrdinalIgnoreCase)))
            return "Ningún rol vigente de la persona es compatible con esta concesión.";
        return null;
    }

    /// <summary>Motivo de rechazo de una DENEGACIÓN, o null si es admisible (sólo sobre patentes heredadas con efecto real).</summary>
    public static string? MotivoNoDenegable(string patente, IReadOnlySet<string> heredadas)
    {
        var c = Clase(patente);
        if (c == null) return "El permiso específico no está clasificado.";
        if (c.Inerte != null) return "No tiene efecto: " + c.Inerte;
        if (!c.Denegable) return "El permiso específico no admite denegación individual.";
        if (!heredadas.Contains(patente)) return "El permiso específico no se hereda actualmente: no hay nada que denegar.";
        return null;
    }

    private static readonly Regex Espacios = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Etiqueta = new(@"<[^>]*>", RegexOptions.Compiled);

    /// <summary>Normaliza (NFC, recorte, espacios colapsados) y valida el motivo. Devuelve el error o null.</summary>
    public static string? ValidarMotivo(string? motivo, out string normalizado)
    {
        normalizado = string.Empty;
        if (string.IsNullOrWhiteSpace(motivo)) return "El motivo es obligatorio.";
        if (motivo.Any(ch => char.IsControl(ch))) return "El motivo debe estar en una sola línea y sin caracteres de control.";
        var n = Espacios.Replace(motivo.Normalize(NormalizationForm.FormC).Trim(), " ");
        if (n.Length < MotivoMinimo || n.Length > MotivoMaximo)
            return $"El motivo debe tener entre {MotivoMinimo} y {MotivoMaximo} caracteres.";
        if (n.Count(char.IsLetter) < 3) return "El motivo debe contener texto descriptivo.";
        if (Etiqueta.IsMatch(n)) return "El motivo no puede contener etiquetas HTML.";
        normalizado = n;
        return null;
    }
}
