using System.Net.Mail;
using MecaniCar360.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
namespace MecaniCar360.E2E;

public sealed class CapturedEmail(IConfiguration config) : EmailService(config)
{
    // Deliberately keep no addresses, bodies or tokens in logs/reports.
    public int Count { get; private set; }
    protected override Task EnviarMensajeAsync(SmtpClient smtp, MailMessage mail)
    { Count++; return Task.CompletedTask; }
}

public static class TestComposition
{
    public static void ReplaceServices(IServiceCollection services, string run)
    {
        services.RemoveAll<EmailService>();
        services.AddSingleton<CapturedEmail>();
        services.AddSingleton<EmailService>(sp => sp.GetRequiredService<CapturedEmail>());
        foreach (var d in services.Where(d => d.ServiceType == typeof(IHostedService) &&
            (d.ImplementationType == typeof(AusenciasTurnosWorker) || d.ImplementationType == typeof(RecordatoriosWorker))).ToArray()) services.Remove(d);
        services.AddDataProtection().UseEphemeralDataProtectionProvider().SetApplicationName("MC360-E2E-" + run);
    }
}

// Never format framework log state: it can contain URLs, SQL parameters and tokens.
public sealed class MetadataLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new MetadataLogger();
    public void Dispose() { }
    private sealed class MetadataLogger : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Warning;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState,Exception?,string> formatter)
        { if (IsEnabled(level)) Console.Error.WriteLine($"E2E_HOST {level} Event={id.Id} Type={ex?.GetType().Name ?? "none"}"); }
    }
}
