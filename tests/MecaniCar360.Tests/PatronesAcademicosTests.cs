using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Patterns.Composite;
using MecaniCar360.Patterns.Observer;
using MecaniCar360.Patterns.State;
using Xunit;

namespace MecaniCar360.Tests;

public class PatronesAcademicosTests
{
    [Fact]
    public void Composite_RecorreFamiliasAnidadasSinDuplicarNiRepetirCiclos()
    {
        var raiz = new FamiliaPermiso(new Familia { Id = 1, Nombre = "Raiz" });
        var hija = new FamiliaPermiso(new Familia { Id = 2, Nombre = "Hija" });
        var patente = new PatentePermiso(new Patente { Id = 1, Nombre = "TURNOS_VER" });
        var duplicada = new PatentePermiso(new Patente { Id = 2, Nombre = "turnos_ver" });
        var inactiva = new PatentePermiso(new Patente
        {
            Id = 3,
            Nombre = "TURNOS_EDITAR",
            Activo = false
        });

        raiz.Agregar(hija);
        hija.Agregar(patente);
        hija.Agregar(duplicada);
        hija.Agregar(inactiva);
        hija.Agregar(raiz);

        Assert.Equal(new[] { "TURNOS_VER" }, raiz.ObtenerPatentes());
        Assert.True(raiz.TienePermiso("turnos_ver"));
        Assert.False(raiz.TienePermiso("TURNOS_EDITAR"));
    }

    [Fact]
    public void State_CambiaEstadoYRegistraHistorial()
    {
        var orden = new OrdenTrabajo
        {
            Id = 17,
            EstadoActual = EstadoOrden.EsperandoAprobacion
        };

        new OrdenStateService().CambiarEstado(orden, new EstadoAprobadoHandler());

        Assert.Equal(EstadoOrden.Aprobado, orden.EstadoActual);
        var historial = Assert.Single(orden.HistorialEstados);
        Assert.Equal(17, historial.OrdenTrabajoId);
        Assert.Equal(EstadoOrden.Aprobado, historial.Estado);
    }

    [Fact]
    public void State_NoPermiteCambiarUnaOrdenEntregada()
    {
        var orden = new OrdenTrabajo { EstadoActual = EstadoOrden.Entregado };

        Assert.Throws<InvalidOperationException>(() =>
            new OrdenStateService().CambiarEstado(orden, new EstadoAprobadoHandler()));

        Assert.Equal(EstadoOrden.Entregado, orden.EstadoActual);
        Assert.Empty(orden.HistorialEstados);
    }

    [Fact]
    public async Task Observer_NotificaSuscriptoresYRespetaAltaUnicaYBaja()
    {
        var observador = new ObservadorDePrueba();
        var subject = new OrdenSubject(Array.Empty<IOrdenObserver>());
        var orden = new OrdenTrabajo();
        subject.Suscribir(observador);
        subject.Suscribir(observador);

        await subject.NotificarAsync(orden, "presupuesto enviado");
        subject.Desuscribir(observador);
        await subject.NotificarAsync(orden, "evento posterior");

        Assert.Equal(new[] { "presupuesto enviado" }, observador.Eventos);
    }

    private sealed class ObservadorDePrueba : IOrdenObserver
    {
        public List<string> Eventos { get; } = new();

        public Task ActualizarAsync(OrdenTrabajo orden, string evento)
        {
            Eventos.Add(evento);
            return Task.CompletedTask;
        }
    }
}
