using Microsoft.EntityFrameworkCore;
using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Models;
using Xunit;

namespace MecaniCar360.Tests;

public class SeguridadRegistroTests
{
    [Theory]
    [InlineData(typeof(Familia), "Familias", "Id", "Id,Nombre,Descripcion,Activo,FamiliaPadreId")]
    [InlineData(typeof(Patente), "Patentes", "Id", "Id,Nombre,Descripcion,Activo")]
    [InlineData(typeof(RolFamilia), "RolFamilias", "RolId,FamiliaId", "RolId,FamiliaId")]
    [InlineData(typeof(FamiliaPatente), "FamiliaPatentes", "FamiliaId,PatenteId", "FamiliaId,PatenteId")]
    public void TablasDePermisos_EstanProtegidasConClavesYCamposDeterministas(Type tipo, string tabla, string claves, string campos)
    {
        var e = Assert.Single(RegistroEntidadesProtegidas.Todas, x => x.Tipo == tipo);
        Assert.Equal(tabla, e.Tabla);
        Assert.Equal(claves, string.Join(",", e.Claves));
        Assert.Equal(campos, string.Join(",", e.Campos));
        Assert.All(e.Claves, k => Assert.Contains(k, e.Campos));
    }

    [Fact]
    public void ModeloEf_TablasDePermisosTienenDvhYNombresTecnicosUnicos_SinAbrirConexion()
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=SoloMetadatos;Integrated Security=true;Connect Timeout=1").Options);
        foreach (var t in new[] { typeof(Familia), typeof(Patente), typeof(RolFamilia), typeof(FamiliaPatente), typeof(Rol), typeof(PersonaRol) })
            Assert.NotNull(db.Model.FindEntityType(t)!.FindProperty("DVH"));
        foreach (var t in new[] { typeof(Rol), typeof(Familia), typeof(Patente) })
            Assert.Contains(db.Model.FindEntityType(t)!.GetIndexes(),
                i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "Nombre" }));
        Assert.Equal(2, db.Model.FindEntityType(typeof(RolFamilia))!.FindPrimaryKey()!.Properties.Count);
        Assert.Equal(2, db.Model.FindEntityType(typeof(FamiliaPatente))!.FindPrimaryKey()!.Properties.Count);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void PatentesRetiradas_NoSeVerificanEnNingunControlador()
    {
        var campo = typeof(MecaniCar360.Attributes.PermisoAttribute).GetField("_patentes",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var declaradas = typeof(MecaniCar360.Attributes.PermisoAttribute).Assembly.GetTypes()
            .Where(t => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => new[] { (System.Reflection.MemberInfo)t }.Concat(t.GetMethods()))
            .SelectMany(m => m.GetCustomAttributes(typeof(MecaniCar360.Attributes.PermisoAttribute), false))
            .SelectMany(a => (string[])campo.GetValue(a)!).ToHashSet();
        Assert.All(InicializadorBD.PatentesRetiradas, p => Assert.DoesNotContain(p, declaradas));
        // Las decisiones de presupuesto del CLIENTE siguen usando sus propias patentes.
        Assert.Contains("CLIENTE_PRESUPUESTO_APROBAR", declaradas);
        Assert.Contains("CLIENTE_PRESUPUESTO_RECHAZAR", declaradas);
    }

    [Fact]
    public void Vistas_NoRompenExpresionesRazorAntesDeToString()
    {
        // Guarda de regresión del defecto de Detalle.cshtml: una expresión implícita termina en el salto de línea.
        var raiz = AppContext.BaseDirectory;
        while (raiz != null && !File.Exists(Path.Combine(raiz, "MecaniCar360.csproj"))) raiz = Path.GetDirectoryName(raiz);
        Assert.NotNull(raiz);
        var ofensivas = Directory.EnumerateFiles(Path.Combine(raiz!, "Views"), "*.cshtml", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f).Select((l, i) => (f, i, l)))
            .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.l, @"^\s*\.ToString\(\s*$|^\s*\.ToString\(\s*""[^""]*""\s*\)\s*$"))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}").ToList();
        Assert.Empty(ofensivas);
    }
}
