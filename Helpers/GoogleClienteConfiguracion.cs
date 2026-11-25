namespace MecaniCar360.Helpers;

// Constantes conservadas para interpretar identidades históricas. No habilita OAuth.
public static class GoogleClienteConfiguracion
{
    public const string Externa = "GoogleClienteTemporal";
    public const string EmailVerificado = "google:email_verified";
    public static bool Disponible(IConfiguration config) => false;
    public static void AgregarGoogleCliente(this IServiceCollection services, IConfiguration config) { }
}
