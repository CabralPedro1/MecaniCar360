namespace MecaniCar360.Models.Enums
{
    /// <summary>Resultado de un cierre anticipado de la orden (la orden queda en Finalizado, sin FechaFin ni garantía).</summary>
    public enum ResultadoCierreOrden
    {
        /// <summary>La reparación no había comenzado (la orden estaba en Pendiente, Diagnóstico, EsperandoAprobación o Aprobado).</summary>
        CerradaSinReparacion = 0,
        /// <summary>La reparación estaba en curso (EnReparación) y se canceló.</summary>
        ReparacionCancelada = 1,
        /// <summary>Cierre administrativo de una orden cuyo presupuesto inicial fue rechazado (materiales declarados, sin reparación).</summary>
        PresupuestoInicialRechazado = 2
    }

    public enum MotivoCierreOrden
    {
        DesistimientoCliente = 0,
        SinRespuestaCliente = 1,
        ImposibilidadTecnica = 2,
        AmpliacionRechazadaSinContinuidad = 3,
        Otro = 4
    }
}
