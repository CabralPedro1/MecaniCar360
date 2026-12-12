using System.ComponentModel.DataAnnotations;
using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;

using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

public class OnboardingClienteTests
{
    [Fact]
    public void MigracionPublica_SoloCambiaNulabilidad_YDownNoInventaEmisor()
    {
        var migration = new MecaniCar360.Migrations.PermitirInvitacionClientePublica();
        var up = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.AlterColumnOperation>(Assert.Single(migration.UpOperations));
        Assert.Equal("InvitacionesCliente", up.Table);
        Assert.Equal("EmitidaPorUsuarioId", up.Name);
        Assert.True(up.IsNullable);
        Assert.Equal(2, migration.DownOperations.Count);
        var guard = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>(migration.DownOperations[0]);
        Assert.Contains("IS NULL", guard.Sql);
        Assert.Contains("THROW", guard.Sql);
        var down = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.AlterColumnOperation>(migration.DownOperations[1]);
        Assert.False(down.IsNullable);
        Assert.Null(down.DefaultValue);
    }

    [Fact]
    public void InvitacionPublica_FkOpcional_MantieneRestrict()
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=SoloModelo;Integrated Security=true").Options);
        var entidad = db.Model.FindEntityType(typeof(InvitacionCliente))!;
        Assert.True(entidad.FindProperty(nameof(InvitacionCliente.EmitidaPorUsuarioId))!.IsNullable);
        Assert.Equal(DeleteBehavior.Restrict, entidad.GetForeignKeys().Single(f =>
            f.Properties.Any(p => p.Name == nameof(InvitacionCliente.EmitidaPorUsuarioId))).DeleteBehavior);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Theory]
    [InlineData(null, null, "Solicitud web")]
    [InlineData(1, "operador", "Emitida por operador")]
    public void PresentacionEmisor(int? id, string? nombre, string esperado) =>
        Assert.Equal(esperado, OrigenInvitacion.Describir(id, nombre));

    [Fact]
    public void PersonaParcial_NoInventaDatos_YPermiteDetectarDniPendiente()
    {
        var persona = new Persona { Nombre = "Cliente", Apellido = "Prueba", Email = "cliente@example.invalid" };
        Assert.Equal(new[] { "DNI" }, DatosRecepcionCliente.Faltantes(persona));
        persona.Dni = "12345678";
        Assert.Empty(DatosRecepcionCliente.Faltantes(persona));
        Assert.Null(persona.Telefono);
        Assert.Null(persona.Usuario);
    }

    [Theory]
    [InlineData(null, null, null, 3)]
    [InlineData("  ", "Prueba", "123", 1)]
    [InlineData("Cliente", "", "123", 1)]
    public void DatosRecepcion_CentralizaFaltantes(string? nombre, string? apellido, string? dni, int total) =>
        Assert.Equal(total, DatosRecepcionCliente.Faltantes(new Persona { Nombre = nombre, Apellido = apellido, Dni = dni }).Count);

    [Theory]
    [InlineData("", "Apellido", "cliente@example.invalid", false)]
    [InlineData("Nombre", "", "cliente@example.invalid", false)]
    [InlineData("Nombre", "Apellido", "invalido", false)]
    [InlineData("Nombre", "Apellido", "", false)]
    [InlineData("Nombre", "Apellido", "cliente@example.invalid", true)]
    public void Solicitud_ValidaDatosMinimos(string nombre, string apellido, string email, bool valido)
    {
        var vm = new RegistroClienteViewModel { Nombre = nombre, Apellido = apellido, Email = email };
        Assert.Equal(valido, Validator.TryValidateObject(vm, new(vm), new List<ValidationResult>(), true));
    }

}
