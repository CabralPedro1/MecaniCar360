using System.Reflection;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Patterns.State;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MecaniCar360.Tests;

// Autorización estructural del cierre / cancelación (la ejecución con base de datos está en CierreOrdenSqlTests).
public class CierreOrdenAutorizacionTests
{
    private static MethodInfo[] Acciones() =>
        typeof(OrdenTrabajoController).GetMethods().Where(m => m.Name == "Cerrar").ToArray();

    [Fact]
    public void GetYPost_ExigenLaPatenteEspecificaOrdenCerrar_NoOrdenModificar()
    {
        var acciones = Acciones();
        Assert.Equal(2, acciones.Length);
        foreach (var accion in acciones)
        {
            var atributo = Assert.Single(accion.GetCustomAttributes<PermisoAttribute>());
            var patentes = Assert.IsType<string[]>(typeof(PermisoAttribute)
                .GetField("_patentes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(atributo));
            Assert.Equal(new[] { "ORDEN_CERRAR" }, patentes);
        }
    }

    [Fact]
    public void Post_EsHttpPostConAntiforgery_YElModeloNoExponeCamposSensibles()
    {
        var post = Assert.Single(Acciones(), m => m.GetCustomAttribute<HttpPostAttribute>() != null);
        Assert.NotNull(post.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        Assert.Equal(typeof(CerrarOrdenRequest), Assert.Single(post.GetParameters()).ParameterType);
        // El actor sale de la sesión: la solicitud no trae usuario, estado ni resultado.
        var propiedades = typeof(CerrarOrdenRequest).GetProperties().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "Detalle", "Motivo", "OrdenTrabajoId", "Realizadas", "Utilizadas" }, propiedades);
    }

    [Theory]
    [InlineData(EstadoOrden.Pendiente, true)]
    [InlineData(EstadoOrden.Diagnostico, true)]
    [InlineData(EstadoOrden.EsperandoAprobacion, true)]
    [InlineData(EstadoOrden.Aprobado, true)]
    [InlineData(EstadoOrden.EnReparacion, true)]
    [InlineData(EstadoOrden.Finalizado, false)]
    [InlineData(EstadoOrden.Rechazado, true)]
    [InlineData(EstadoOrden.Entregado, false)]
    public void SoloLosEstadosOperativosAdmitenCierre_YTodosCierranEnFinalizado(EstadoOrden estado, bool admite)
    {
        var orden = new OrdenTrabajo { Id = 1, EstadoActual = estado };
        Assert.Equal(admite, orden.Estado.AdmiteCierre);
        Assert.Equal(admite, orden.Estado.PuedeTransicionarA(EstadoOrden.Finalizado));
        if (!admite) return;
        orden.Estado.Transicionar(orden, EstadoOrden.Finalizado);
        Assert.Equal(EstadoOrden.Finalizado, orden.EstadoActual);
        Assert.Null(orden.FechaFin);
        Assert.False(orden.Estado.AdmiteTrabajoTecnico);
        Assert.False(orden.Estado.AdmiteSalidaStock);
        Assert.False(orden.Estado.AdmiteCierre);
    }

    [Fact]
    public void LaTransicionADevolverloAEsperandoAprobacionDesdeAprobadoOReparacionYaNoExiste()
    {
        foreach (var estado in new[] { EstadoOrden.Aprobado, EstadoOrden.EnReparacion })
        {
            var orden = new OrdenTrabajo { EstadoActual = estado };
            Assert.False(orden.Estado.PuedeTransicionarA(EstadoOrden.EsperandoAprobacion));
            Assert.False(orden.Estado.PuedeTransicionarA(EstadoOrden.Rechazado));   // el rechazo sólo corresponde al presupuesto inicial
            Assert.True(orden.Estado.AdmiteAmpliacion);
        }
    }
}
