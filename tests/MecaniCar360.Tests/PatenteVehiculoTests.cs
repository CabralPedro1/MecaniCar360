using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

public class PatenteVehiculoTests
{
    [Theory]
    [InlineData("AB123CD", "AB123CD")]
    [InlineData("ab123cd", "AB123CD")]
    [InlineData(" AB 123 CD ", "AB123CD")]
    [InlineData("AB-123-CD", "AB123CD")]
    [InlineData("ab.123.cd", "AB123CD")]
    [InlineData("abc 123", "ABC123")]
    [InlineData(null, "")]
    public void Normalizar_QuitaSeparadoresYPasaAMayusculas(string? ingresada, string esperada) =>
        Assert.Equal(esperada, PatenteVehiculo.Normalizar(ingresada));

    [Theory]
    [InlineData("AB123CD", true)]
    [InlineData("ABC123", true)]
    [InlineData("123ABC", false)]
    [InlineData("AB12CD", false)]
    [InlineData("ABCD123", false)]
    [InlineData("AB123C", false)]
    [InlineData("HOLA", false)]
    [InlineData("AÑ123CD", false)]
    [InlineData("ab123cd", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void FormatoValido_AceptaSoloMercosurYAnterior(string? patente, bool esperado) =>
        Assert.Equal(esperado, PatenteVehiculo.FormatoValido(patente));

    [Theory]
    [InlineData("ab-123-cd", null, null, "AB123CD")]
    [InlineData("abc 123", null, null, "ABC123")]
    [InlineData("12-34", null, PatenteVehiculo.MensajeFormato, "1234")]
    [InlineData("", null, null, "")]                       // la patente vacía la informa la validación general
    [InlineData("123abc", "123ABC", null, "123ABC")]       // registrada antes de la regla y sin cambios: se puede editar
    [InlineData("HOLA", "123ABC", PatenteVehiculo.MensajeFormato, "HOLA")]
    [InlineData("AB 123 CD", "AB123CD", null, "AB123CD")]
    public void Validar_ExigeFormatoSoloSiLaPatenteEsNuevaOCambia(string ingresada, string? actual, string? error, string normalizada)
    {
        Assert.Equal(error, PatenteVehiculo.Validar(ingresada, actual, out var resultado));
        Assert.Equal(normalizada, resultado);
    }

    [Theory]
    [InlineData("HOLA")]
    [InlineData("AB12CD")]
    public async Task Alta_RechazaFormatoInvalidoSinConsultarNiEscribir(string patente)
    {
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conexion).Options);
        var servicio = new VehiculoService(db, new PermisoService(db), null!);
        var vehiculo = new Vehiculo { Patente = patente, Anio = 2026, MarcaManual = "Otra", ModeloManual = "Manual" };
        var resultado = await (Task<ServiceResult>)typeof(VehiculoService)
            .GetMethod("CrearValidadoAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(servicio, new object?[] { vehiculo, null })!;
        Assert.False(resultado.Exitoso);
        Assert.Equal(PatenteVehiculo.MensajeFormato, resultado.Mensaje);
        Assert.Empty(db.ChangeTracker.Entries());
    }
}
