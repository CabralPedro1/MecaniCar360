namespace MecaniCar360.Tests;

/// Servidores donde las pruebas SQL pueden crear y borrar datos: la instancia local autorizada y, sólo dentro
/// de GitHub Actions, el LocalDB descartable del propio ejecutor.
internal static class ServidorSqlDePrueba
{
    public const string Local = @"BOOK-JKTL5UI49E\CABRALPEDRO";
    public const string Actions = @"(localdb)\MSSQLLocalDB";

    public static bool Permitido(string servidor) => Permitido(servidor, Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true");

    internal static bool Permitido(string servidor, bool enActions) => servidor == Local || enActions && servidor == Actions;
}

public class ServidorSqlDePruebaTests
{
    [Xunit.Fact]
    public void LocalDb_SoloSeAdmiteEnGitHubActions()
    {
        Xunit.Assert.True(ServidorSqlDePrueba.Permitido(ServidorSqlDePrueba.Local, false));
        Xunit.Assert.False(ServidorSqlDePrueba.Permitido(ServidorSqlDePrueba.Actions, false));
        Xunit.Assert.True(ServidorSqlDePrueba.Permitido(ServidorSqlDePrueba.Actions, true));
        Xunit.Assert.False(ServidorSqlDePrueba.Permitido("localhost", true));
    }
}
