namespace MecaniCar360.Models;

public enum TipoRecordatorio { TurnoDeManana = 1, VolverAlTaller = 2 }

/// Constancia de un recordatorio automático: evita repetirlo aunque la aplicación se reinicie.
public sealed class RecordatorioCliente
{
    public int Id { get; set; }
    public TipoRecordatorio Tipo { get; set; }
    /// Turno recordado, o persona si es un aviso para volver al taller.
    public int RecursoId { get; set; }
    /// Fecha del turno o de la última visita. Si cambia (reprogramó o volvió), la cuenta empieza de nuevo.
    public DateTime Referencia { get; set; }
    /// Qué aviso es dentro de la misma cuenta (1, 2, 3).
    public int Numero { get; set; }
    public DateTime Fecha { get; set; }
}
