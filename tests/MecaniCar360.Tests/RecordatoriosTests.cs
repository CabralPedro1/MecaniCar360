using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

public class RecordatoriosTests
{
    private static readonly DateTime Visita = new(2026, 1, 31, 17, 0, 0);

    [Theory]
    [InlineData(2026, 7, 30, 0)]  // Todavía no se cumplieron seis meses.
    [InlineData(2026, 8, 1, 1)]
    [InlineData(2027, 1, 30, 1)]  // Entre un plazo y otro sigue siendo el mismo aviso: no se repite.
    [InlineData(2027, 2, 1, 2)]
    [InlineData(2027, 8, 1, 3)]
    [InlineData(2028, 2, 1, 0)]   // Tres avisos sin volver: no se insiste.
    [InlineData(2031, 1, 1, 0)]   // Cliente muy antiguo al activar la función.
    public void Contador_AvisaCadaSeisMesesSinVolver(int anio, int mes, int dia, int esperado) =>
        Assert.Equal(esperado, RecordatoriosService.NumeroDeAviso(Visita, new DateTime(anio, mes, dia, 18, 0, 0), 6));

    [Fact]
    public void Contador_VuelveACeroSiElClienteVuelve_YSeDesactivaConCero()
    {
        var hoy = Visita.AddMonths(7);
        Assert.Equal(1, RecordatoriosService.NumeroDeAviso(Visita, hoy, 6));
        Assert.Equal(0, RecordatoriosService.NumeroDeAviso(hoy.AddDays(-1), hoy, 6));
        Assert.Equal(0, RecordatoriosService.NumeroDeAviso(Visita, hoy, 0));
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(9, true)]
    [InlineData(19, true)]
    [InlineData(20, false)]
    public void SoloSeEnviaDeDia(int hora, bool esperado) =>
        Assert.Equal(esperado, RecordatoriosService.HorarioDeEnvio(Visita.Date.AddHours(hora)));

    [Fact]
    public void LasConsultasSeTraducenASql()
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=not-used.invalid;Database=NeverOpened;Integrated Security=True").Options);
        var servicio = new RecordatoriosService(db, null!, null!, null!, null!);
        Assert.Contains("RecordatoriosCliente", servicio.TurnosDeManana(Visita).ToQueryString());
        var ausentes = servicio.ClientesSinVolver(Visita, 6).ToQueryString();
        Assert.Contains("MAX(", ausentes);
        Assert.Contains("[FechaEgreso] IS NULL", ausentes);
    }

    [Fact]
    public void Correos_DicenLaFechaYComoSeguir()
    {
        var turno = AvisosClienteService.Recordatorio("Frenos", Visita, new ReglasLlegada(15, 30));
        Assert.Equal("31/01/2026 a las 17:00", turno.Destacado);
        Assert.Contains("Frenos", turno.Parrafos[0]);
        Assert.Contains("31/01/2026", AvisosClienteService.Regreso(Visita).Parrafos[0]);
        Assert.Equal(10, (int)TipoRecursoNotificacion.NuevoTurno);
    }
}
