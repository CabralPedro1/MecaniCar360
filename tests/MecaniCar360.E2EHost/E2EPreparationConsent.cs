namespace MecaniCar360.E2E;
public static class E2EPreparationConsent
{
    public static bool IsAuthorized(string[] args, string? prepare, string? execute, string? concurrency, string? integration) =>
        args.SequenceEqual(new[]{"prepare-e2e","--confirm-create-isolated","--confirm-grant-host"}) &&
        prepare == "1" && execute == "0" && concurrency == "0" && integration == "0";
}