using MecaniCar360.Models.DTOs;

namespace MecaniCar360.Services;

// Una sola grilla para validación, disponibilidad y calendario. No transforma turnos históricos.
public sealed record HorarioRecepcion(TimeSpan Primera, TimeSpan Limite, int Intervalo, int Capacidad)
{
    public TimeSpan Ultima => Primera.Add(TimeSpan.FromMinutes(
        Math.Floor((Limite - Primera).TotalMinutes / Intervalo) * Intervalo));

    public static ServiceResult<HorarioRecepcion> Leer(IConfiguration config)
    {
        bool Entero(string clave, int defecto, out int valor) =>
            int.TryParse(config["ConfiguracionTaller:" + clave] ?? defecto.ToString(), out valor);
        if (!TimeSpan.TryParse(config["ConfiguracionTaller:HoraApertura"] ?? "08:00", out var abre) ||
            !TimeSpan.TryParse(config["ConfiguracionTaller:HoraCierre"] ?? "18:00", out var cierra) ||
            !Entero("MargenDespuesAperturaMinutos", 30, out var despues) ||
            !Entero("MargenAntesCierreMinutos", 60, out var antes) ||
            !Entero("DuracionFranjaTurnoMinutos", 45, out var intervalo) ||
            !Entero("TurnosPorFranja", 2, out var capacidad) ||
            abre < TimeSpan.Zero || cierra >= TimeSpan.FromDays(1) || abre >= cierra ||
            despues < 0 || despues > 1440 || antes < 0 || antes > 1440 ||
            intervalo < 1 || intervalo > 1440 || capacidad < 1)
            return ServiceResult<HorarioRecepcion>.Error("Revise horarios, márgenes, intervalo y capacidad de recepción.");
        var primera = abre.Add(TimeSpan.FromMinutes(despues));
        var limite = cierra.Subtract(TimeSpan.FromMinutes(antes));
        if (primera > limite || primera >= cierra)
            return ServiceResult<HorarioRecepcion>.Error("Los márgenes no dejan horarios de recepción disponibles.");
        return ServiceResult<HorarioRecepcion>.Ok(new(primera, limite, intervalo, capacidad));
    }

    public IEnumerable<DateTime> Horarios(DateTime fecha)
    {
        for (var hora = fecha.Date.Add(Primera); hora <= fecha.Date.Add(Ultima); hora = hora.AddMinutes(Intervalo))
            yield return hora;
    }

    // Programada: exactamente sobre la grilla (primera..última franja). Inmediata: no está atada a la grilla; se admite desde la
    // primera recepción hasta el límite de recepción (cierre menos margen), y consume la franja en la que ocurre (InicioFranja).
    public bool Admite(DateTime fecha, bool inmediata = false) => fecha.TimeOfDay >= Primera &&
        (inmediata ? fecha.TimeOfDay <= Limite : fecha.TimeOfDay <= Ultima && (fecha.TimeOfDay - Primera).Ticks % TimeSpan.FromMinutes(Intervalo).Ticks == 0);

    public DateTime InicioFranja(DateTime fecha) => fecha.Date.Add(Primera).AddMinutes(
        Math.Floor((fecha.TimeOfDay - Primera).TotalMinutes / Intervalo) * Intervalo);

    // Fuera de la ventana original se conserva una fila informativa sin disponibilidad.
    public DateTime FilaCalendario(DateTime fecha) => fecha.TimeOfDay < Primera ||
        fecha.TimeOfDay >= Ultima.Add(TimeSpan.FromMinutes(Intervalo)) ? fecha : InicioFranja(fecha);

    public int Restantes(int ocupadosHorario, int cupoDiario, int ocupadosDia) =>
        Math.Max(0, Math.Min(Capacidad - ocupadosHorario, cupoDiario - ocupadosDia));
}

public sealed record HorarioDisponible(DateTime Fecha, int CuposRestantes);
