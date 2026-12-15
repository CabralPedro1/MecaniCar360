namespace MecaniCar360.Concurrency;

// Reloj controlable: los vencimientos de 24/48 h se verifican sin esperar tiempo real.
internal sealed class RelojPrueba(DateTimeOffset? inicio = null) : TimeProvider
{
    private DateTimeOffset ahora = inicio ?? DateTimeOffset.UtcNow;
    public DateTimeOffset Ahora { get => ahora; set => ahora = value; }
    public void Avanzar(TimeSpan t) => ahora += t;
    public override DateTimeOffset GetUtcNow() => ahora;
}
