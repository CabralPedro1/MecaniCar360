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
    [InlineData("AB\t123\tCD", "AB123CD")]
    [InlineData("AB 123 CD", "AB123CD")]
    [InlineData("AB 123CD", "AB 123CD")]        // fuera del conjunto explícito: no se quita y no pasa el formato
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
    [InlineData("123abc", "123-ABC", null, "123-ABC")]     // histórica con separadores, sin cambio: se conserva tal cual
    [InlineData("AB123CD", "AB-123-CD", null, "AB-123-CD")]
    [InlineData("HOLA", "123-ABC", PatenteVehiculo.MensajeFormato, "HOLA")]
    [InlineData("ZQ321XY", "123-ABC", null, "ZQ321XY")]
    public void Validar_ExigeFormatoSoloSiLaPatenteEsNuevaOCambia(string ingresada, string? actual, string? error, string normalizada)
    {
        Assert.Equal(error, PatenteVehiculo.Validar(ingresada, actual, out var resultado));
        Assert.Equal(normalizada, resultado);
    }

    [Fact]
    public void ComparacionCanonica_SeTraduceASqlSinEvaluarEnMemoria()
    {
        // Sólo genera el texto SQL: no abre conexión.
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=sin-conexion;Database=sin-conexion;Trusted_Connection=True").Options);
        var sql = VehiculoService.ConPatenteCanonica(db.Vehiculos, "AB123CD").ToQueryString();
        Assert.Contains("UPPER(REPLACE(", sql);
        Assert.Contains("[v].[Patente]", sql);
        // SQL y Normalizar deben quitar exactamente el mismo conjunto de separadores.
        Assert.Equal(PatenteVehiculo.Separadores.Count, System.Text.RegularExpressions.Regex.Matches(sql, @"REPLACE\(").Count);
        foreach (var separador in PatenteVehiculo.Separadores)
        {
            Assert.Contains($"N'{separador}', N''", sql);
            Assert.Equal("AB123CD", PatenteVehiculo.Normalizar($"ab{separador}123{separador}cd"));
        }
    }

    [Fact]
    public void EspacioFueraDelConjunto_SeRechazaPorFormato() =>
        Assert.Equal(PatenteVehiculo.MensajeFormato, PatenteVehiculo.Validar("AB 123CD", null, out _));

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
