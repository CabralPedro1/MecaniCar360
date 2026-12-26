using System.Net.NetworkInformation;
using MecaniCar360.Data;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using MecaniCar360.E2E;

if (args.SequenceEqual(new[]{"--runner-identity"})) { Console.WriteLine(E2EPreflight.Runner); return 0; }
var preflight=args.SequenceEqual(new[]{"--preflight"});
var diagnostic = new E2EPreflightDiagnostic();
try
{
    if(args.SequenceEqual(new[]{"--verify-package"}))
    {
        E2EPackage.Verify(AppContext.BaseDirectory);
        Console.WriteLine("E2E_PACKAGE_OK; compiled Razor and static assets; no MVC or SQL.");
        return 0;
    }
    if ((!preflight && args.Length != 0) || (!preflight && Environment.GetEnvironmentVariable("MC360_E2E_EXECUTE") != "1") ||
        (preflight && Environment.GetEnvironmentVariable("MC360_E2E_PREFLIGHT") != "1"))
        throw new InvalidOperationException("Explicit E2E host authorization required.");
    diagnostic.Enter(E2EPreflightStage.Configuration);
    string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException("Missing E2E setting.");
    var target = E2ETarget.Parse(Env("MC360_E2E_RUN_ID"), Env("MC360_E2E_CONNECTION"), Env("MC360_E2E_URL"));
    await E2EPreflight.VerifyAsync(target, preflight ? diagnostic.Enter : null);
    if(preflight) { Console.WriteLine("E2E_SQL_PREFLIGHT_OK; SELECT only; host not started.");return 0; }
    var nonce = Env("MC360_E2E_NONCE");
    if (!Guid.TryParseExact(nonce,"N",out _)) throw new InvalidOperationException("Invalid host nonce.");
    var root = Path.GetFullPath(Env("MC360_E2E_REPO"));
    var privateRoot = Path.GetFullPath(Env("MC360_E2E_WORK"));
    var app = MecaniCar360.Program.CrearAplicacion(new[]{"--environment","E2E","--applicationName","MecaniCar360","--contentRoot",root}, builder =>
    {
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {
            ["ConnectionStrings:DefaultConnection"] = target.Connection, ["Arranque:ModoAceptacion"] = "true",
            ["Integridad:DirectorioIncidentes"] = Path.Combine(privateRoot,"integrity"),
            ["Evidencias:Directorio"] = Path.Combine(privateRoot,"uploads"),
            ["Smtp:Host"] = "invalid.example", ["Smtp:Port"] = "1", ["Smtp:User"] = "e2e@example.invalid",
            ["Smtp:Password"] = "unused-test-transport", ["Smtp:EnableSsl"] = "true",
            ["Invitaciones:UrlBase"] = target.Url.ToString(), ["BootstrapAdmin:UrlBase"] = target.Url.ToString(),
            ["ConfiguracionTaller:HoraApertura"] = "08:00", ["ConfiguracionTaller:HoraCierre"] = "18:00",
            ["ConfiguracionTaller:DuracionFranjaTurnoMinutos"] = "45", ["ConfiguracionTaller:TurnosPorFranja"] = "2",
            ["ConfiguracionTaller:MargenDespuesAperturaMinutos"] = "30", ["ConfiguracionTaller:MargenAntesCierreMinutos"] = "60",
            // El circuito reserva una franja futura y la recibe en la misma corrida.
            ["ConfiguracionTaller:MinutosAnticipoIngreso"] = "1000000"
        });
        builder.WebHost.UseUrls(target.Url.ToString()).UseWebRoot(Path.Combine(root,"wwwroot"));
        builder.Logging.ClearProviders(); builder.Logging.AddProvider(new MetadataLoggerProvider());
        TestComposition.ReplaceServices(builder.Services,target.RunId);
    });
    if (!app.Services.GetRequiredService<EstadoIntegridad>().Resultado.EsValida)
        throw new InvalidOperationException("Host integrity unavailable.");
    // Test executable only; contains no secret and permits no mutation/authentication.
    app.MapGet("/__e2e/ready", () => Results.Json(new { runId=target.RunId, nonce, pid=Environment.ProcessId }));
    await app.RunAsync();
    return 0;
}
catch (Exception ex)
{
    if (preflight) Console.Error.WriteLine(diagnostic.Failure());
    else Console.Error.WriteLine("E2E_HOST_STOP " + ex.GetType().Name);
    return 1;
}
