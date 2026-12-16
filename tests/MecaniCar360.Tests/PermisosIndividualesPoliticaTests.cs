using System.Text.RegularExpressions;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Tests;

public sealed class PermisosIndividualesPoliticaTests
{
    private static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "MecaniCar360.csproj"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Raíz no encontrada.");
    }

    private static HashSet<string> CatalogoSembrado()
    {
        var fuente = File.ReadAllText(Path.Combine(Raiz(), "Data", "InicializadorBD.cs"));
        var cuerpo = fuente[fuente.IndexOf("private static void CrearPatentes", StringComparison.Ordinal)..];
        cuerpo = cuerpo[..cuerpo.IndexOf("private static void CrearPatente(", StringComparison.Ordinal)];
        var nombres = Regex.Matches(cuerpo, @"CrearPatente\(\s*(?:context\s*,\s*)""([A-Z0-9_]+)""").Select(m => m.Groups[1].Value).ToHashSet();
        foreach (var extra in new[] { "SEGURIDAD_ADMINISTRAR", "CLIENTE_VEHICULO_CREAR", "ORDEN_CERRAR", "USUARIO_PERMISOS_ADMINISTRAR" }) nombres.Add(extra);
        return nombres;
    }

    [Fact]
    public void TodaPatenteDelCatalogoEstaClasificada_YNingunaClasificadaEsFantasma()
    {
        var catalogo = CatalogoSembrado();
        Assert.Equal(85, catalogo.Count);
        Assert.Equal(catalogo.OrderBy(x => x), PoliticaPermisosIndividuales.Clasificadas.OrderBy(x => x));
        Assert.DoesNotContain("STOCK_MOVIMIENTO", catalogo);
    }

    [Fact]
    public void LasDependenciasDeclaradasSeRefierenAPatentesClasificadas()
    {
        foreach (var p in PoliticaPermisosIndividuales.Clasificadas)
            foreach (var r in PoliticaPermisosIndividuales.Clase(p)!.Requiere)
                Assert.NotNull(PoliticaPermisosIndividuales.Clase(r));
    }

    [Fact]
    public void NoClasificadaAdministrativaReservadaClienteInerte_NoSeConcedeNiSeDeniegaSalvoReglaExplicita()
    {
        var roles = new[] { "CAJA" };
        var todas = new HashSet<string>(PoliticaPermisosIndividuales.Clasificadas, StringComparer.OrdinalIgnoreCase);
        Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoConcedible("PATENTE_NUEVA_SIN_CLASIFICAR", roles, new HashSet<string>()));
        Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoDenegable("PATENTE_NUEVA_SIN_CLASIFICAR", todas));
        foreach (var p in PoliticaPermisosIndividuales.Clasificadas)
        {
            var c = PoliticaPermisosIndividuales.Clase(p)!;
            if (c.Categoria is CategoriaPatente.Administrativa or CategoriaPatente.Reservada or CategoriaPatente.Cliente || c.Inerte != null)
                Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoConcedible(p, roles, new HashSet<string>()));
            if (c.Categoria is CategoriaPatente.Reservada or CategoriaPatente.Cliente || c.Inerte != null)
                Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoDenegable(p, todas));
        }
        Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoDenegable(PoliticaPermisosIndividuales.PatenteAdministracion, todas));
        foreach (var inerte in new[] { "STOCK_CREAR", "STOCK_MODIFICAR", "PERSONA_MODIFICAR", "PERSONA_DESACTIVAR" })
            Assert.NotNull(PoliticaPermisosIndividuales.Clase(inerte)!.Inerte);
    }

    [Fact]
    public void ConcesionesInicialesLimitadasYCompatiblesConElRol()
    {
        var con = PoliticaPermisosIndividuales.Clasificadas.Where(p => PoliticaPermisosIndividuales.Clase(p)!.ConcedibleA.Count > 0)
            .OrderBy(p => p).ToArray();
        Assert.Equal(new[] { "CATEGORIA_VER", "NOTIFICACION_VER", "STOCK_VER" }, con);
        Assert.Null(PoliticaPermisosIndividuales.MotivoNoConcedible("STOCK_VER", new[] { "CAJA" }, new HashSet<string>()));
        Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoConcedible("STOCK_VER", new[] { "MECANICO" }, new HashSet<string>()));
        Assert.NotNull(PoliticaPermisosIndividuales.MotivoNoConcedible("STOCK_VER", new[] { "CAJA" }, new HashSet<string> { "STOCK_VER" }));   // ya heredada
    }

    [Theory]
    [InlineData("corto", false)]
    [InlineData("Motivo válido de diez o más", true)]
    [InlineData("   Motivo   con   espacios   extra   ", true)]
    [InlineData("línea uno\nlínea dos válida", false)]
    [InlineData("<script>alert(1)</script>", false)]
    [InlineData("1234567890", false)]
    public void Motivo_NormalizaYValida(string motivo, bool valido)
    {
        var error = PoliticaPermisosIndividuales.ValidarMotivo(motivo, out var normalizado);
        Assert.Equal(valido, error == null);
        if (valido) Assert.DoesNotContain("  ", normalizado);
    }

    [Fact]
    public void CodigosDeAuditoriaDePermisosIndividuales_EstanTodosEnElCatalogo()
    {
        var fuente = File.ReadAllText(Path.Combine(Raiz(), "Services", "PermisosIndividualesService.cs")) +
            File.ReadAllText(Path.Combine(Raiz(), "Data", "InicializadorBD.cs")) + File.ReadAllText(Path.Combine(Raiz(), "Data", "DivisionPatentes.cs"));
        var emitidos = Regex.Matches(fuente, @"""((?:PERMISO_INDIVIDUAL_|SESIONES_REVOCADAS_POR_PERMISOS|CATALOGO_PATENTE_DIVIDIDA)[A-Z_]*)""")
            .Select(m => m.Groups[1].Value).ToHashSet();
        Assert.True(emitidos.Count >= 8);
        var catalogo = MecaniCar360.Models.ViewModels.CatalogoAuditoria.Operaciones.Select(o => o.Codigo).ToHashSet();
        Assert.All(emitidos, c => Assert.Contains(c, catalogo));
    }

    [Fact]
    public void Motivo_Maximo250()
    {
        Assert.Null(PoliticaPermisosIndividuales.ValidarMotivo(new string('a', 250), out _));
        Assert.NotNull(PoliticaPermisosIndividuales.ValidarMotivo(new string('a', 251), out _));
        Assert.NotNull(PoliticaPermisosIndividuales.ValidarMotivo(null, out _));
    }

    [Fact]
    public void RolesOperativos_ExcluyenAdminYCliente()
    {
        Assert.True(PoliticaPermisosIndividuales.EsRolOperativo("CAJA", false));
        Assert.True(PoliticaPermisosIndividuales.EsRolOperativo("MECANICO", false));
        Assert.True(PoliticaPermisosIndividuales.EsRolOperativo("STOCK", false));
        Assert.False(PoliticaPermisosIndividuales.EsRolOperativo("ADMIN", false));
        Assert.False(PoliticaPermisosIndividuales.EsRolOperativo("CLIENTE", true));
    }

    [Fact]
    public void TodoPermisoUsadoPorElCodigoYLasVistasEstaEnElCatalogo_YSinReferenciasAlNombreRetirado()
    {
        var catalogo = CatalogoSembrado();
        var retirado = new Regex(@"""STOCK_MOVIMIENTO""");
        var patron = new Regex(@"(?:Permiso\(|TienePermisoAsync\([^,()]+,\s*|UsuarioAutorizadoAsync\([^,()]+,\s*)""([A-Z][A-Z0-9_]+)""");
        foreach (var dir in new[] { "Controllers", "Services", "Views" })
            foreach (var f in Directory.GetFiles(Path.Combine(Raiz(), dir), "*.*", SearchOption.AllDirectories).Where(x => x.EndsWith(".cs") || x.EndsWith(".cshtml")))
            {
                var texto = File.ReadAllText(f);
                if (Path.GetFileName(f) != "PoliticaPermisosIndividuales.cs")
                    Assert.False(retirado.IsMatch(texto), $"Referencia a STOCK_MOVIMIENTO en {f}");
                foreach (Match m in patron.Matches(texto))
                    Assert.True(catalogo.Contains(m.Groups[1].Value), $"{Path.GetFileName(f)} usa {m.Groups[1].Value}, ausente del catálogo");
            }
    }

    private static PermisoService.DetallePermisosPersona Detalle(string rol, string[] heredadas, params (string P, EfectoPatente E)[] excepciones) =>
        new(1, 10, true, true, false, false, new[] { new PermisoService.RolVigenteDetalle(1, rol, true) },
            heredadas.ToDictionary(h => h, _ => new PermisoService.OrigenPatente(new[] { rol }, new[] { "F" }), StringComparer.OrdinalIgnoreCase),
            excepciones.Select(x => new PermisoService.ExcepcionDetalle(x.P, x.E, "motivo previo valido", DateTime.UtcNow, 1)).ToList(),
            new HashSet<string>(heredadas, StringComparer.OrdinalIgnoreCase), new[] { rol });

    [Fact]
    public void VistaPrevia_CuentaInactivaConservaLaConfiguracionSinMostrarAccesoEfectivo()
    {
        var d = Detalle("STOCK", new[] { "STOCK_VER", "STOCK_SALIDA_REGISTRAR" }) with
        {
            CuentaActiva = false, Efectivas = new HashSet<string>()
        };
        var vista = PermisosIndividualesService.Evaluar(d, new[] { new CambioPermiso("STOCK_SALIDA_REGISTRAR", AccionPermiso.Denegar) });
        var item = Assert.Single(vista.Items);
        Assert.True(vista.HayCambios);
        Assert.False(item.EfectivoAntes);
        Assert.False(item.EfectivoDespues);
        Assert.True(vista.ReduceAcceso); // Se conserva la revocación preventiva de sesiones.
    }

    [Fact]
    public void VistaPrevia_CuentaInactivaAdvierteSoloPorDependenciasConfiguradas()
    {
        var d = Detalle("STOCK", new[] { "STOCK_VER", "PROVEEDOR_VER", "STOCK_INGRESO_REGISTRAR", "STOCK_SALIDA_REGISTRAR" },
            ("STOCK_SALIDA_REGISTRAR", EfectoPatente.Denegar)) with
        {
            CuentaActiva = false, Efectivas = new HashSet<string>()
        };
        var vista = PermisosIndividualesService.Evaluar(d, new[] { new CambioPermiso("PROVEEDOR_VER", AccionPermiso.Denegar) });
        var item = Assert.Single(vista.Items);
        Assert.Null(item.Error);
        Assert.False(item.EfectivoAntes);
        Assert.False(item.EfectivoDespues);
        Assert.Contains("STOCK_INGRESO_REGISTRAR", Assert.Single(item.Advertencias));
    }

    [Fact]
    public void VistaPrevia_NoAdviertePorUnaDependenciaDenegadaEnElMismoLote()
    {
        var d = Detalle("STOCK", new[] { "STOCK_VER", "PROVEEDOR_VER", "STOCK_INGRESO_REGISTRAR" });
        var vista = PermisosIndividualesService.Evaluar(d, new[]
        {
            new CambioPermiso("PROVEEDOR_VER", AccionPermiso.Denegar),
            new CambioPermiso("STOCK_INGRESO_REGISTRAR", AccionPermiso.Denegar)
        });
        Assert.False(vista.HayErrores);
        Assert.Empty(vista.Items.Single(i => i.Patente == "PROVEEDOR_VER").Advertencias);
    }

    [Fact]
    public void Evaluar_DenegacionPrevaleceYSePreviene_ElResultadoEfectivo()
    {
        var d = Detalle("STOCK", new[] { "STOCK_VER", "PROVEEDOR_VER", "STOCK_INGRESO_REGISTRAR", "STOCK_SALIDA_REGISTRAR" });
        var v = PermisosIndividualesService.Evaluar(d, new[] { new CambioPermiso("STOCK_SALIDA_REGISTRAR", AccionPermiso.Denegar) });
        var it = Assert.Single(v.Items);
        Assert.True(it.EfectivoAntes); Assert.False(it.EfectivoDespues); Assert.Null(it.Error); Assert.True(v.ReduceAcceso);
    }

    [Fact]
    public void Evaluar_Rechaza_DenegarNoHeredada_ConcederHeredada_ConcederInerte_ConcederNoClasificada_Repetidas()
    {
        var d = Detalle("CAJA", new[] { "PAGO_REGISTRAR", "STOCK_CREAR" });
        var v = PermisosIndividualesService.Evaluar(d, new[]
        {
            new CambioPermiso("ROL_CREAR", AccionPermiso.Denegar),        // no se hereda
            new CambioPermiso("PAGO_REGISTRAR", AccionPermiso.Permitir),  // ya se hereda
            new CambioPermiso("STOCK_CREAR", AccionPermiso.Denegar),      // inerte
            new CambioPermiso("NO_EXISTE", AccionPermiso.Permitir),       // no clasificada
            new CambioPermiso("NO_EXISTE", AccionPermiso.Denegar)         // repetida
        });
        Assert.True(v.HayErrores); Assert.False(v.HayCambios);
        Assert.All(v.Items, i => Assert.NotNull(i.Error));
    }

    [Fact]
    public void Evaluar_ConcesionSinDependencia_AdvierteSinBloquear_YRestablecerEsIdempotente()
    {
        var d = Detalle("STOCK", new[] { "STOCK_VER", "PROVEEDOR_VER", "STOCK_INGRESO_REGISTRAR" });
        var v = PermisosIndividualesService.Evaluar(d, new[] { new CambioPermiso("PROVEEDOR_VER", AccionPermiso.Denegar) });
        Assert.Null(v.Items[0].Error);
        Assert.Contains(v.Items[0].Advertencias, a => a.Contains("STOCK_INGRESO_REGISTRAR"));   // advierte, no bloquea
        var r = PermisosIndividualesService.Evaluar(d, new[] { new CambioPermiso("PAGO_REGISTRAR", AccionPermiso.Heredar) });
        Assert.False(r.HayCambios);   // sin excepción previa: nada que restablecer
    }
}
