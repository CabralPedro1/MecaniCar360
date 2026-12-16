using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MecaniCar360.Tests;

public class HorariosRecepcionTests
{
    private static IConfiguration Config(params (string Clave, string Valor)[] valores) => new ConfigurationBuilder()
        .AddInMemoryCollection(valores.ToDictionary(x => "ConfiguracionTaller:" + x.Clave, x => (string?)x.Valor)).Build();
    private static HorarioRecepcion Predeterminado => HorarioRecepcion.Leer(Config()).Data!;
    [Fact]
    public void Grilla_ExactaDoceHorariosSinPausa()
    {
        var h = Predeterminado;
        Assert.Equal(new[] { "08:30", "09:15", "10:00", "10:45", "11:30", "12:15", "13:00", "13:45", "14:30", "15:15", "16:00", "16:45" },
            h.Horarios(new DateTime(2026, 12, 1)).Select(x => x.ToString("HH:mm")));
        Assert.Equal(2, h.Capacidad);
        Assert.Equal(24, h.Horarios(DateTime.Today).Count() * h.Capacidad);
        Assert.Equal(TimeSpan.FromHours(17), h.Limite);
    }
    [Theory]
    [InlineData(8, 0, false)] [InlineData(8, 29, false)] [InlineData(8, 30, true)]
    [InlineData(8, 45, false)] [InlineData(9, 15, true)] [InlineData(12, 15, true)]
    [InlineData(16, 45, true)] [InlineData(17, 0, false)] [InlineData(18, 0, false)]
    public async Task Reserva_ValidaEnServidorAntesDeAccederASql(int hora, int minuto, bool esperado)
    {
        var fecha = DateTime.Today.AddDays(1).AddHours(hora).AddMinutes(minuto);
        Assert.Equal(esperado, Predeterminado.Admite(fecha));
        if (esperado) return; // El rechazo real no debe necesitar SQL.
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=SoloDiseno;Integrated Security=true;Connect Timeout=1").Options);
        var svc = new AgendaService(db, Config(), new PermisoService(db));
        var metodo = typeof(AgendaService).GetMethod("ValidarDisponibilidadAsync", BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(DateTime) }, null)!;
        var r = await (Task<ServiceResult>)metodo.Invoke(svc, new object[] { fecha })!;
        Assert.False(r.Exitoso);
        Assert.Contains("08:30", r.Mensaje); Assert.Contains("16:45", r.Mensaje);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
    [Theory]
    [InlineData("MargenDespuesAperturaMinutos", "-1")]
    [InlineData("MargenAntesCierreMinutos", "-1")]
    [InlineData("MargenDespuesAperturaMinutos", "600")]
    [InlineData("DuracionFranjaTurnoMinutos", "0")]
    [InlineData("DuracionFranjaTurnoMinutos", "incorrecto")]
    [InlineData("TurnosPorFranja", "0")]
    [InlineData("HoraApertura", "19:00")]
    [InlineData("HoraCierre", "25:00")]
    public void ConfiguracionInvalida_NoOfreceReservas(string clave, string valor) =>
        Assert.False(HorarioRecepcion.Leer(Config((clave, valor))).Exitoso);
    [Fact]
    public void ConfiguracionAlternativa_RespetaMargenesYCapacidad()
    {
        var h = HorarioRecepcion.Leer(Config(("HoraApertura", "09:00"), ("HoraCierre", "14:00"),
            ("MargenDespuesAperturaMinutos", "15"), ("MargenAntesCierreMinutos", "30"),
            ("DuracionFranjaTurnoMinutos", "60"), ("TurnosPorFranja", "3"))).Data!;
        Assert.Equal(new[] { "09:15", "10:15", "11:15", "12:15", "13:15" }, h.Horarios(DateTime.Today).Select(x => x.ToString("HH:mm")));
        Assert.Equal(3, h.Capacidad);
    }
    [Theory]
    [InlineData(0, 24, 0, 2)] [InlineData(1, 24, 10, 1)] [InlineData(2, 24, 10, 0)]
    [InlineData(0, 24, 23, 1)] [InlineData(0, 0, 2, 0)] [InlineData(3, 1, 3, 0)]
    public void CuposRestantes_InterseccionDiariaYHoraria(int horario, int cupo, int dia, int esperado) =>
        Assert.Equal(esperado, Predeterminado.Restantes(horario, cupo, dia));
    [Fact]
    public void HistoricosEInmediatos_SeAgrupanSinReescribirFechas()
    {
        var dia = new DateTime(2026, 12, 1); var h = Predeterminado;
        Assert.Equal(dia.AddHours(8), h.FilaCalendario(dia.AddHours(8)));
        Assert.Equal(dia.AddHours(8.5), h.FilaCalendario(dia.AddHours(9)));
        Assert.Equal(dia.AddHours(17.5), h.FilaCalendario(dia.AddHours(17.5)));
        Assert.True(h.Admite(dia.AddHours(9), true));
        Assert.True(h.Admite(dia.AddHours(16).AddMinutes(50), true));   // pasada la última franja programada (16:45), dentro del límite
        Assert.True(h.Admite(dia.AddHours(17), true));                  // el límite (cierre menos margen) es inclusivo
        Assert.False(h.Admite(dia.AddHours(17).AddSeconds(1), true));
        Assert.False(h.Admite(dia.AddHours(16).AddMinutes(50), false)); // la programada sigue atada a la grilla
        Assert.Equal(dia.AddHours(16.75), h.InicioFranja(dia.AddHours(16).AddMinutes(50))); // consume la última franja
        Assert.False(h.Admite(dia.AddHours(8), true));
    }
    // Reproduce de forma determinista el borde del circuito de facturación (grilla 00:00-23:59 cada minuto): la atención inmediata
    // se admite hasta el límite de recepción (23:59:00 con cierre 23:59 y margen 0); 23:59:37 queda fuera (el guardia del circuito se mantiene).
    // No es un defecto del sistema sino una dependencia del reloj real en el arnés.
    [Theory]
    [InlineData("2026-12-15 23:58:59", true)] [InlineData("2026-12-15 23:59:00", true)] [InlineData("2026-12-15 23:59:37", false)]
    [InlineData("2026-12-16 00:00:00", true)] [InlineData("2026-12-16 00:00:01", true)]
    public void AtencionInmediata_GrillaDeTodoElDia_BordeDeCambioDeDia(string instante, bool admitida)
    {
        var h = HorarioRecepcion.Leer(Config(("HoraApertura", "00:00"), ("HoraCierre", "23:59"), ("DuracionFranjaTurnoMinutos", "1"),
            ("MargenDespuesAperturaMinutos", "0"), ("MargenAntesCierreMinutos", "0"))).Data!;
        var t = DateTime.Parse(instante, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(admitida, h.Admite(t, true));
        // La franja y el día de cupo se calculan con la misma fecha efectiva: al pasar a las 00:00 pertenece al día nuevo.
        if (admitida) Assert.Equal(t.Date, h.InicioFranja(t).Date);
    }
    [Fact]
    public void MigracionPendienteYConfiguracion_Inicializan24Y30()
    {
        var op = Assert.Single(new MecaniCar360.Migrations.ConfigurarCuposRecepcion().UpOperations
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.InsertDataOperation>());
        Assert.Equal(24, op.Values[0, Array.IndexOf(op.Columns, "CupoDiario")]);
        Assert.Equal(30, op.Values[0, Array.IndexOf(op.Columns, "ToleranciaMinutos")]);
        var json = System.Text.Json.JsonDocument.Parse(CalificacionEntregaTests.Fuente("appsettings.json"));
        var c = json.RootElement.GetProperty("ConfiguracionTaller");
        Assert.Equal(45, c.GetProperty("DuracionFranjaTurnoMinutos").GetInt32());
        Assert.Equal(30, c.GetProperty("MargenDespuesAperturaMinutos").GetInt32());
        Assert.Equal(60, c.GetProperty("MargenAntesCierreMinutos").GetInt32());
        Assert.Equal(2, c.GetProperty("TurnosPorFranja").GetInt32());
    }
}
