namespace MecaniCar360.E2E;

// Closed vocabulary: never format exception messages, SQL values or environment data.
public enum E2EPreflightStage
{
    Authorization=1, Configuration=2, WindowsIdentity=3, Connection=4,
    IsolationQuery=5, IsolationMarker=6, RestrictedPrivileges=7, ServerPermissions=8,
    SessionQuery=9, SessionIdentity=10, RequiredPermissions=11, ConcurrencyIsolation=12,
    DatabasePermissions=13, Model=14, Migrations=15, Integrity=16, Port=17
}
public sealed class E2EPreflightDiagnostic
{
    public E2EPreflightStage Stage { get; private set; } = E2EPreflightStage.Authorization;
    public void Enter(E2EPreflightStage stage) => Stage = stage;
    public string Failure() => Describe(Stage);
    public static string Describe(E2EPreflightStage stage)
    {
        var description = stage switch
        {
            E2EPreflightStage.Authorization => "Autorizacion explicita del proceso rechazada.",
            E2EPreflightStage.Configuration => "Configuracion E2E ausente o invalida.",
            E2EPreflightStage.WindowsIdentity => "Identidad Windows no autorizada.",
            E2EPreflightStage.Connection => "No se pudo abrir la conexion SQL aislada.",
            E2EPreflightStage.IsolationQuery => "No se pudo consultar la evidencia de aislamiento.",
            E2EPreflightStage.IsolationMarker => "Destino o marcas E2E no coinciden.",
            E2EPreflightStage.RestrictedPrivileges => "Privilegios o acceso a base principal no cumplen el aislamiento.",
            E2EPreflightStage.ServerPermissions => "Consulta o validacion de permisos de servidor fallida.",
            E2EPreflightStage.SessionQuery => "No se pudo consultar la sesion y preparacion.",
            E2EPreflightStage.SessionIdentity => "Identidad SQL o estado de preparacion no coinciden.",
            E2EPreflightStage.RequiredPermissions => "Falta un permiso requerido en la base aislada.",
            E2EPreflightStage.ConcurrencyIsolation => "Existe acceso a una base de concurrencia.",
            E2EPreflightStage.DatabasePermissions => "Consulta o validacion de permisos efectivos de base fallida.",
            E2EPreflightStage.Model => "Modelo EF y snapshot no coinciden o no se pudieron comparar.",
            E2EPreflightStage.Migrations => "Migraciones aplicadas no coinciden o no se pudieron consultar.",
            E2EPreflightStage.Integrity => "Integridad no satisfactoria o verificacion no disponible.",
            E2EPreflightStage.Port => "Puerto ocupado o consulta de puertos fallida.",
            _ => "Etapa de diagnostico desconocida."
        };
        return Enum.IsDefined(stage)
            ? $"E2E_PREFLIGHT_FAIL PF{(int)stage:000} stage={stage}; {description}"
            : "E2E_PREFLIGHT_FAIL PF000; " + description;
    }
}
