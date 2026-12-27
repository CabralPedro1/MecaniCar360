using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Patterns.Observer;
using MecaniCar360.Patterns.State;
using MecaniCar360.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Threading.RateLimiting;

namespace MecaniCar360
{
    public class Program
    {
        public const string LoginRateLimitPolicy = "LoginPorIp";

        public static void Main(string[] args)
        {
            if (args.Contains(BootstrapAdminLocal.Comando, StringComparer.Ordinal))
            {
                Environment.ExitCode = BootstrapAdminLocal.EjecutarAsync(args).GetAwaiter().GetResult();
                return;
            }
            CrearAplicacion(args).Run();
        }

        // Composition hook for a separate test executable; normal startup is unchanged.
        public static WebApplication CrearAplicacion(string[] args, Action<WebApplicationBuilder>? configurar = null)
        {
            var builder = WebApplication.CreateBuilder(args);
            builder.Services.AddSingleton(sp => new EstadoIntegridad(
                Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath,
                    builder.Configuration["Integridad:DirectorioIncidentes"] ?? "App_Data/Integridad")),
                builder.Environment.WebRootPath ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot")));
            builder.Services.AddScoped<IntegridadService>();


            // =====================================
            // MVC
            // =====================================

            builder.Services.AddControllersWithViews(options =>
            {
                options.ModelBinderProviders.Insert(0, new DecimalFormularioBinderProvider());
                // Mensajes de validación y etiquetas en español (sólo texto; las reglas no cambian).
                var validacionEspanol = new MecaniCar360.Helpers.ValidacionEspanolProvider();
                options.ModelMetadataDetailsProviders.Add(validacionEspanol);
                MecaniCar360.Helpers.ValidacionEspanolProvider.ConfigurarEnlace(options.ModelBindingMessageProvider);
            });

            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                EmisionCorreoCuenta.ConfigurarLimiteHttp(options);
                options.AddPolicy(LoginRateLimitPolicy, context =>
                {
                    var ip = context.Connection.RemoteIpAddress;
                    if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
                    return RateLimitPartition.GetTokenBucketLimiter(ip?.ToString() ?? "unknown",
                        _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = 20,
                            TokensPerPeriod = 1,
                            ReplenishmentPeriod = TimeSpan.FromSeconds(3),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                });
                options.OnRejected = async (context, cancellationToken) =>
                {
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                        context.HttpContext.Response.Headers.RetryAfter =
                            Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                    context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                    await context.HttpContext.Response.WriteAsync(
                        "Demasiados intentos. Espere antes de volver a intentar.", cancellationToken);
                };
            });


            // =====================================
            // DB CONTEXT
            // =====================================

            builder.Services.AddDbContext<MecaniCarContext>(
                options =>
                    options.UseSqlServer(
                        builder.Configuration
                            .GetConnectionString(
                                "DefaultConnection"))
            );


            // =====================================
            // AUTHENTICATION
            // =====================================

            builder.Services
                .AddAuthentication(
                    CookieAuthenticationDefaults
                        .AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath =
                        "/Account/Login";

                    options.AccessDeniedPath =
                        "/Account/AccesoDenegado";

                    options.ExpireTimeSpan =
                        TimeSpan.FromHours(8);

                    options.SlidingExpiration = true;

                    options.Cookie.HttpOnly = true;
                    options.Cookie.SecurePolicy =
                        MecaniCar360.Helpers.PoliticaCookies.Secure(builder.Environment);
                    options.Cookie.SameSite =
                        SameSiteMode.Lax;

                    options.Events = new CookieAuthenticationEvents
                    {
                        OnValidatePrincipal = async context =>
                        {
                            var claim = context.Principal?
                                .FindFirst(ClaimTypes.NameIdentifier);

                            var stamp = context.Principal?.FindFirst(MecaniCar360.Models.Usuario.SecurityStampClaim)?.Value;
                            if (string.IsNullOrWhiteSpace(stamp) || claim == null ||
                                !int.TryParse(
                                    claim.Value,
                                    out int usuarioId))
                            {
                                context.RejectPrincipal();
                                context.HttpContext.RequestServices.GetRequiredService<SessionManager>().CerrarSesion();
                                await context.HttpContext.SignOutAsync(
                                    CookieAuthenticationDefaults.AuthenticationScheme);
                                return;
                            }

                            var db = context.HttpContext.RequestServices
                                .GetRequiredService<MecaniCarContext>();

                            var usuario = await db.Usuarios.AsNoTracking()
                                .Where(u =>
                                    u.Id == usuarioId &&
                                    u.Activo &&
                                    u.Persona.Activo)
                                .Select(u => new { u.SecurityStamp }).SingleOrDefaultAsync();
                            var vigente = usuario != null && string.Equals(usuario.SecurityStamp, stamp, StringComparison.Ordinal);

                            Guid? sesionId = null;
                            try { sesionId = MecaniCar360.Models.SesionAuditoria.LeerId(context.Principal); }
                            catch (UnauthorizedAccessException) { vigente = false; }
                            vigente = vigente && sesionId.HasValue && await db.SesionesAuditoria.AsNoTracking()
                                .AnyAsync(s => s.Id == sesionId && s.UsuarioId == usuarioId && s.CierreUtc == null);
                            if (!vigente)
                            {
                                context.RejectPrincipal();
                                context.HttpContext.RequestServices.GetRequiredService<SessionManager>().CerrarSesion();
                                await context.HttpContext.SignOutAsync(
                                    CookieAuthenticationDefaults.AuthenticationScheme);
                            }
                        }
                    };
                });


            // =====================================
            // AUTHORIZATION
            // =====================================

            // Autenticación local mediante cookie y credenciales.
            builder.Services.AddAuthorization();


            // =====================================
            // SESSION
            // =====================================

            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSingleton<SessionManager>();
            builder.Services.AddSession(options =>
            {
                options.IdleTimeout =
                    TimeSpan.FromMinutes(60);

                options.Cookie.HttpOnly =
                    true;

                options.Cookie.IsEssential =
                    true;

                options.Cookie.SecurePolicy =
                    MecaniCar360.Helpers.PoliticaCookies.Secure(builder.Environment);
                options.Cookie.SameSite =
                    SameSiteMode.Lax;
            });

            builder.Services.AddAntiforgery(options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy =
                    MecaniCar360.Helpers.PoliticaCookies.Secure(builder.Environment);
            });


            // =====================================
            // SERVICES
            // =====================================

            builder.Services.AddScoped<CategoriaService>();
builder.Services.AddScoped<ConfiguracionNegocioService>();
builder.Services.AddScoped<CatalogoServiciosService>();
builder.Services.AddScoped<OrdenCompraService>();
builder.Services.AddScoped<AltaPersonalService>();
            builder.Services.AddScoped(sp => new PermisosVista(
                sp.GetRequiredService<PermisoService>().ResolverParaVistaAsync,
                sp.GetRequiredService<IHttpContextAccessor>()));
            builder.Services.AddScoped<AltaClienteService>();
            builder.Services.AddScoped<IdentidadClienteService>();
            builder.Services.AddSingleton(AutorregistroOpciones.Leer(builder.Configuration));
            builder.Services.AddScoped<RegistroClienteService>();
            builder.Services.AddScoped<AutorregistroMantenimientoService>();

            builder.Services.AddScoped<VehiculoPropioAltaService>();
            builder.Services.AddScoped<DatosClienteService>();
            builder.Services.AddScoped<RegistroCompletoClienteService>();
            builder.Services.AddScoped<PresentacionCuentaService>();
            builder.Services.AddScoped<SeguridadClienteService>();
            builder.Services.AddScoped<ActivacionAdminService>();
            builder.Services.AddScoped<ClienteHabilitadoService>();
            builder.Services.AddScoped<InvitacionClienteService>();
            builder.Services.AddScoped<AgendaService>();
            builder.Services.AddScoped<RecepcionAgendaService>();
            builder.Services.AddHostedService<AusenciasTurnosWorker>();
            builder.Services.AddScoped<RecordatoriosService>();
            builder.Services.AddHostedService<RecordatoriosWorker>();
            builder.Services.AddHostedService<AutorregistroMantenimientoWorker>();
            builder.Services.AddScoped<AuditoriaService>();
            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
            builder.Services.AddScoped<SeguridadService>();
            builder.Services.AddScoped<InicioOperativoService>();
            builder.Services.AddScoped<DashboardService>();
            builder.Services.AddScoped<ReportesService>();
            builder.Services.AddScoped<ModeloService>();
            builder.Services.AddScoped<EvidenciaTrabajoService>();
            builder.Services.AddSingleton<AlmacenEvidencias>();
            builder.Services.AddScoped<CalificacionTrabajoService>();

            builder.Services.AddScoped<TurnoService>();

            builder.Services.AddScoped<
                IngresoVehiculoService>();

            builder.Services.AddScoped<
                OrdenTrabajoService>();

            builder.Services.AddScoped<
                OrdenStateService>();

            builder.Services.AddScoped<
                PresupuestoService>();

            builder.Services.AddScoped<
                CierreOrdenService>();

            builder.Services.AddScoped<
                FacturaService>();

            builder.Services.AddScoped<
                StockService>();

            builder.Services.AddScoped<
                ProveedorService>();

            builder.Services.AddScoped<
                MarcaService>();

            builder.Services.AddScoped<
                VehiculoService>();

            builder.Services.AddScoped<
                DominioVehicularService>();

            builder.Services.AddScoped<
                RolService>();

            builder.Services.AddScoped<
                PersonaService>();

            builder.Services.AddSingleton(BloqueoCuentaOpciones.Leer(builder.Configuration, builder.Environment));
            builder.Services.AddScoped<BloqueoCuentaService>();
            builder.Services.AddScoped<
                AccountService>();

            builder.Services.AddScoped<
                UsuarioService>();

            builder.Services.AddScoped<
                PermisoService>();

            builder.Services.AddScoped<PermisosIndividualesService>();

            builder.Services.AddScoped<
                ConsultaPermisosService>();

            builder.Services.AddScoped<
                EmailService>();

            builder.Services.AddScoped<AvisosClienteService>();
            builder.Services.AddScoped<ComprobantesService>();
            builder.Services.AddScoped<CajaService>();

            builder.Services.AddScoped<
                NotificacionService>();
            builder.Services.AddScoped<INotificacionesInicio, NotificacionesInicio>();

            builder.Services.AddScoped<
                DiagnosticoService>();

            builder.Services.AddScoped<
                GarantiaService>();


            // =====================================
            // OBSERVER PATTERN
            // =====================================

            builder.Services.AddScoped<
                IOrdenObserver,
                EmailOrdenObserver>();

            // Los avisos internos se preparan dentro de la transacción de negocio.
            // El observer externo de email permanece después del commit.

            builder.Services.AddScoped<
                OrdenSubject>();


            // =====================================
            // BUILD
            // =====================================

            configurar?.Invoke(builder);
            var app = builder.Build();


            // =====================================
            // INICIALIZADOR BD
            // =====================================

            using (var scope =
                   app.Services.CreateScope())
            {
                var context =
                    scope.ServiceProvider
                        .GetRequiredService<
                            MecaniCarContext>();

                // Control previo (sólo lectura): detiene el arranque ante una base con historial anterior o desconocido
                // (BaseIncompatibleException); un fallo de conexión compromete la integridad (503). En modo aceptación
                // no se migra ni se siembra, por lo que no se exige.
                var exigirControl = !builder.Configuration.GetValue<bool>("Arranque:ModoAceptacion");

                ArranqueIntegridad.EjecutarAsync(
                    scope.ServiceProvider.GetRequiredService<IntegridadService>(),
                    scope.ServiceProvider.GetRequiredService<EstadoIntegridad>(),
                    () => InicializadorBD.Inicializar(context, builder.Configuration),
                    omitirInicializacion: builder.Configuration.GetValue<bool>("Arranque:ModoAceptacion"),
                    controlPrevio: exigirControl ? () => MecaniCar360.Data.ControlHistorialMigraciones.ExigirCompatible(context) : null).GetAwaiter().GetResult();

                // Diagnóstico de sólo lectura del catálogo de seguridad (también en modo aceptación).
                try
                {
                    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("CatalogoSeguridad");
                    foreach (var mensaje in InicializadorBD.DiagnosticarCatalogo(context))
                        logger.LogWarning("{Mensaje}", mensaje);
                }
                catch { /* sin esquema disponible: la verificación de integridad ya informa el estado */ }
            }


            // =====================================
            // MANEJO DE ERRORES
            // =====================================

            app.UseMiddleware<MecaniCar360.Middleware.CabecerasHtmlMiddleware>();

            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler(
                    "/Home/Error");

                app.UseHsts();
            }

            // Páginas integradas para respuestas vacías (p. ej. 404); el código HTTP original se conserva.
            app.UseStatusCodePagesWithReExecute("/Home/Estado", "?codigo={0}");


            // =====================================
            // MIDDLEWARE
            // =====================================

            app.UseMiddleware<MecaniCar360.Middleware.IntegridadMiddleware>();
            app.UseHttpsRedirection();

            app.UseStaticFiles();

            app.UseRouting();

            app.UseRateLimiter();


            // =====================================
            // SESSION
            // =====================================

            app.UseSession();


            // =====================================
            // AUTHENTICATION
            // =====================================

            app.UseAuthentication();

            app.UseMiddleware<MecaniCar360.Middleware.PrimerLoginMiddleware>();

            app.UseAuthorization();


            // =====================================
            // RUTA PRINCIPAL
            // =====================================

            app.MapControllerRoute(
                name: "default",
                pattern:
                    "{controller=Account}/{action=Login}/{id?}");


            // =====================================
            // EJECUTAR
            // =====================================

            return app;
        }
    }
}
