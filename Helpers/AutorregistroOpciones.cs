namespace MecaniCar360.Helpers;

// Parámetros del ciclo de vida del autorregistro público. Se leen de la sección "Autorregistro".
// La vigencia de cada token (máx. 48 h, ver CK_InvitacionesCliente_Vigencia) es independiente del
// vencimiento definitivo del autorregistro: el token siempre se recorta al vencimiento definitivo.
public sealed record AutorregistroOpciones(TimeSpan Recordatorio, TimeSpan Vencimiento, TimeSpan IntervaloWorker, TimeSpan ReenvioMinimo, int MaxEnviosPublicos = AutorregistroOpciones.MaxEnviosPredeterminado)
{
    public const string Seccion = "Autorregistro";
    // Tope de invitaciones públicas por autorregistro pendiente (SEG-19): acota los correos que un tercero puede provocar hacia una dirección ajena.
    public const int MaxEnviosPredeterminado = 6;
    public static readonly AutorregistroOpciones Predeterminadas = new(TimeSpan.FromHours(24), TimeSpan.FromHours(48),
        TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));

    public static AutorregistroOpciones Leer(IConfiguration config)
    {
        var s = config.GetSection(Seccion);
        double Valor(string clave, double predeterminado)
        {
            var texto = s[clave];
            if (string.IsNullOrWhiteSpace(texto)) return predeterminado;
            if (!double.TryParse(texto, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ||
                double.IsNaN(v) || double.IsInfinity(v))
                throw new InvalidOperationException($"{Seccion}:{clave} no es un número válido.");
            return v;
        }
        var o = new AutorregistroOpciones(TimeSpan.FromHours(Valor("RecordatorioHoras", 24)),
            TimeSpan.FromHours(Valor("VencimientoHoras", 48)), TimeSpan.FromMinutes(Valor("IntervaloMinutos", 5)),
            TimeSpan.FromMinutes(Valor("ReenvioMinimoMinutos", 5)), (int)Valor("MaxEnviosPublicos", MaxEnviosPredeterminado));
        o.Validar();
        return o;
    }

    public void Validar()
    {
        if (Recordatorio <= TimeSpan.Zero) throw new InvalidOperationException("Autorregistro:RecordatorioHoras debe ser positivo.");
        if (Vencimiento <= Recordatorio) throw new InvalidOperationException("Autorregistro:VencimientoHoras debe ser mayor que RecordatorioHoras.");
        if (Vencimiento > TimeSpan.FromDays(30)) throw new InvalidOperationException("Autorregistro:VencimientoHoras no puede superar 720 horas.");
        if (IntervaloWorker < TimeSpan.FromMinutes(1) || IntervaloWorker > Vencimiento - Recordatorio)
            throw new InvalidOperationException("Autorregistro:IntervaloMinutos debe ser de al menos 1 minuto y menor que el lapso entre recordatorio y vencimiento.");
        if (MaxEnviosPublicos is < 1 or > 50) throw new InvalidOperationException("Autorregistro:MaxEnviosPublicos debe estar entre 1 y 50.");
        if (ReenvioMinimo < TimeSpan.FromMinutes(1)) throw new InvalidOperationException("Autorregistro:ReenvioMinimoMinutos debe ser de al menos 1 minuto.");
    }

    // Vigencia del token emitido en 'ahora': nunca supera 48 h ni el vencimiento definitivo.
    public static DateTime ExpiracionToken(DateTime ahora, DateTime? vencimientoDefinitivo)
    {
        var tope = ahora.AddHours(48);
        return vencimientoDefinitivo.HasValue && vencimientoDefinitivo.Value < tope ? vencimientoDefinitivo.Value : tope;
    }
}
