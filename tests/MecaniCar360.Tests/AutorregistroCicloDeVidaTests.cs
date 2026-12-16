﻿using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MecaniCar360.Tests;

// Pruebas sin SQL: opciones, plantilla de correo, modelo/índices y cobertura DVH.
// El comportamiento transaccional (recordatorio, vencimiento, limpieza, concurrencia) se verifica en
// tests/MecaniCar360.ConcurrencyTests (SqlConcurrencyTests.Autorregistro.cs) sobre una base aislada.
public class AutorregistroCicloDeVidaTests
{
    private static IConfiguration Config(params (string, string)[] valores) => new ConfigurationBuilder()
        .AddInMemoryCollection(valores.ToDictionary(v => "Autorregistro:" + v.Item1, v => (string?)v.Item2)).Build();

    [Fact]
    public void OpcionesPredeterminadas_SonLasAcordadas()
    {
        var o = AutorregistroOpciones.Leer(Config());
        Assert.Equal(TimeSpan.FromHours(24), o.Recordatorio);
        Assert.Equal(TimeSpan.FromHours(48), o.Vencimiento);
        Assert.Equal(TimeSpan.FromMinutes(5), o.IntervaloWorker);
        Assert.Equal(TimeSpan.FromMinutes(5), o.ReenvioMinimo);
    }

    [Fact]
    public void TopeDeEnviosPublicos_PredeterminadoSeisYConfigurableEntreUnoYCincuenta()
    {
        Assert.Equal(6, AutorregistroOpciones.Leer(Config()).MaxEnviosPublicos);
        Assert.Equal(3, AutorregistroOpciones.Leer(Config(("MaxEnviosPublicos", "3"))).MaxEnviosPublicos);
        Assert.Throws<InvalidOperationException>(() => AutorregistroOpciones.Leer(Config(("MaxEnviosPublicos", "0"))));
        Assert.Throws<InvalidOperationException>(() => AutorregistroOpciones.Leer(Config(("MaxEnviosPublicos", "51"))));
    }

    [Fact]
    public void Opciones_SeLeenDeConfiguracion()
    {
        var o = AutorregistroOpciones.Leer(Config(("RecordatorioHoras", "12"), ("VencimientoHoras", "36.5"), ("IntervaloMinutos", "2"), ("ReenvioMinimoMinutos", "10")));
        Assert.Equal(TimeSpan.FromHours(12), o.Recordatorio);
        Assert.Equal(TimeSpan.FromHours(36.5), o.Vencimiento);
        Assert.Equal(TimeSpan.FromMinutes(2), o.IntervaloWorker);
        Assert.Equal(TimeSpan.FromMinutes(10), o.ReenvioMinimo);
    }

    [Theory]
    [InlineData("RecordatorioHoras", "0")]
    [InlineData("RecordatorioHoras", "-1")]
    [InlineData("RecordatorioHoras", "abc")]
    [InlineData("RecordatorioHoras", "48")]        // el recordatorio debe ser anterior al vencimiento
    [InlineData("VencimientoHoras", "20")]
    [InlineData("VencimientoHoras", "9999")]
    [InlineData("IntervaloMinutos", "0")]
    [InlineData("IntervaloMinutos", "1441")]        // mayor que el lapso entre recordatorio y vencimiento
    [InlineData("ReenvioMinimoMinutos", "0")]
    public void Opciones_IncoherentesSeRechazan(string clave, string valor) =>
        Assert.Throws<InvalidOperationException>(() => AutorregistroOpciones.Leer(Config((clave, valor))));

    [Fact]
    public void TokenNuncaSuperaElVencimientoDefinitivoNiLas48Horas()
    {
        var t0 = new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);
        Assert.Equal(t0.AddHours(48), AutorregistroOpciones.ExpiracionToken(t0, null));                       // invitación de personal
        Assert.Equal(t0.AddHours(48), AutorregistroOpciones.ExpiracionToken(t0, t0.AddDays(10)));
        Assert.Equal(t0.AddHours(24), AutorregistroOpciones.ExpiracionToken(t0, t0.AddHours(24)));            // recortado al vencimiento
        var reenvio = t0.AddHours(30);
        Assert.Equal(t0.AddHours(48), AutorregistroOpciones.ExpiracionToken(reenvio, t0.AddHours(48)));      // reenviar no extiende el plazo
    }

    [Fact]
    public void Plantilla_PersonalizaCodificaYOfreceAlternativaDeTexto()
    {
        var m = PlantillaCorreo.Construir("Título <b>", "Ana <script>alert(1)</script>", ["Primer párrafo & más."],
            new PlantillaCorreo.Boton("Continuar", "https://localhost:7175/ActivacionCliente/Index#abc"),
            destacado: "CODIGO-123", vencimiento: "Vence el 16/12/2026 a las 10:00 h.", avisos: ["Si no lo solicitó, ignórelo."]);
        Assert.Contains("lang=\"es-AR\"", m.Html);
        Assert.Contains("name=\"viewport\"", m.Html);
        Assert.Contains("@media only screen and (max-width:620px)", m.Html);
        Assert.Contains("MecaniCar360", m.Html);
        Assert.Contains("Hola, Ana &lt;script&gt;", m.Html);
        Assert.DoesNotContain("<script", m.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"https://localhost:7175/ActivacionCliente/Index#abc\"", m.Html);
        Assert.Contains("<code>CODIGO-123</code>", m.Html);
        Assert.Contains("Vence el 16/12/2026", m.Html);
        Assert.Contains("Hola, Ana <script>alert(1)</script>:", m.Texto);    // texto plano: sin HTML
        Assert.Contains("https://localhost:7175/ActivacionCliente/Index#abc", m.Texto);
        Assert.Contains("CODIGO-123", m.Texto);
        Assert.Contains("Si no lo solicitó", m.Texto);
        Assert.DoesNotContain("<p", m.Texto);
    }

    [Fact]
    public void Plantilla_SinNombreUsaSaludoGenerico()
    {
        var m = PlantillaCorreo.Construir("Aviso", null, ["Texto."]);
        Assert.Contains("Hola,", m.Texto);
        Assert.DoesNotContain("href=", m.Html);
    }

    private static MecaniCarContext Contexto() =>
        new(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer("Server=.;Database=NoSeConecta;Trusted_Connection=True;TrustServerCertificate=True").Options);

    [Fact]
    public void Modelo_UnicidadPendienteYVigenciaDelToken_SinConectarALaBase()
    {
        using var db = Contexto();
        Assert.False(db.Database.HasPendingModelChanges());
        var tipo = db.Model.FindEntityType(typeof(AutorregistroCliente))!;
        var correo = tipo.GetIndexes().Single(i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(AutorregistroCliente.EmailNormalizado));
        var persona = tipo.GetIndexes().Single(i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(AutorregistroCliente.PersonaId));
        Assert.True(correo.IsUnique); Assert.Equal("[FechaCierre] IS NULL", correo.GetFilter());
        Assert.True(persona.IsUnique); Assert.Equal("[FechaCierre] IS NULL", persona.GetFilter());
        Assert.Equal(DeleteBehavior.Restrict, tipo.GetForeignKeys().Single().DeleteBehavior);
        var check = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>(db).Model.FindEntityType(typeof(InvitacionCliente))!.GetCheckConstraints().Single(c => c.Name == "CK_InvitacionesCliente_Vigencia");
        Assert.Contains("<= DATEADD(hour, 48, [FechaCreacion])", check.Sql);
    }

    [Fact]
    public void AutorregistroCliente_NoEsDVH_PeroPersonaYRolesSi()
    {
        var protegidas = RegistroEntidadesProtegidas.Todas.Select(e => e.Tipo).ToHashSet();
        Assert.DoesNotContain(typeof(AutorregistroCliente), protegidas);
        Assert.DoesNotContain(typeof(InvitacionCliente), protegidas);
        Assert.Contains(typeof(Persona), protegidas);
        Assert.Contains(typeof(PersonaRol), protegidas);
        Assert.Equal(20, RegistroEntidadesProtegidas.Todas.Count);   // 15 previas + Familias, Patentes, RolFamilias, FamiliaPatentes (SEG-03) + PersonaPatentes
    }

    [Theory]
    [InlineData("AUTORREGISTRO_RECORDATORIO_ENVIADO")]
    [InlineData("AUTORREGISTRO_RECORDATORIO_ENVIO_FALLIDO")]
    [InlineData("AUTORREGISTRO_ACTIVADO")]
    [InlineData("AUTORREGISTRO_VENCIDO")]
    [InlineData("AUTORREGISTRO_ELIMINADO")]
    [InlineData("AUTORREGISTRO_VENCIDO_CONSERVADO")]
    public void Auditoria_AceptaSoloEventosDelCicloDeVida(string accion)
    {
        using var db = Contexto();
        var auditoria = new MecaniCar360.Services.AuditoriaService(db, new Microsoft.AspNetCore.Http.HttpContextAccessor(), null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<MecaniCar360.Services.AuditoriaService>.Instance, null!);
        var m = typeof(MecaniCar360.Services.AuditoriaService).GetMethod("RegistrarAutorregistro", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        m.Invoke(auditoria, new object?[] { accion, 7, "detalle sin datos personales" });
        var a = db.ChangeTracker.Entries<Auditoria>().Single().Entity;
        Assert.Equal("Persona", a.Entidad); Assert.Equal(7, a.EntidadId); Assert.Null(a.UsuarioId);
        Assert.IsType<ArgumentException>(Assert.Throws<System.Reflection.TargetInvocationException>(() => m.Invoke(auditoria, new object?[] { "LOGIN_FALLIDO", 7, null })).InnerException);
    }
}
