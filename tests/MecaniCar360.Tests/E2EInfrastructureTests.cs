using MecaniCar360.E2E;
using MecaniCar360.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace MecaniCar360.Tests;
public class E2EInfrastructureTests
{
    private const string Run="1234567890abcdef1234567890abcdef";
    private static string Connection(string db) => $"Server={E2ETarget.Server};Database={db};Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Enlist=False;MultipleActiveResultSets=False";
    [Theory]
    [InlineData("MecaniCar360")]
    [InlineData("master")]
    [InlineData("MecaniCar360_Concurrency_1234567890abcdef1234567890abcdef")]
    [InlineData("MecaniCar360_E2E_wrong")]
    public void RejectsForeignDatabaseWithoutConnecting(string db) => Assert.Throws<InvalidOperationException>(()=>E2ETarget.Parse(Run,Connection(db),"https://localhost:7275"));
    [Theory]
    [InlineData("http://localhost:7275")]
    [InlineData("https://localhost:7175")]
    [InlineData("https://example.com:7275")]
    [InlineData("https://localhost:7275/path")]
    public void RejectsForeignOrigin(string url) => Assert.Throws<InvalidOperationException>(()=>E2ETarget.Parse(Run,Connection("MecaniCar360_E2E_"+Run),url));
    [Fact] public void AcceptsOnlyExplicitTarget() => Assert.Equal("MecaniCar360_E2E_"+Run,E2ETarget.Parse(Run,Connection("MecaniCar360_E2E_"+Run),"https://localhost:7275").Database);
    [Fact] public void ReplacesOnlyTestTransportAndWorker()
    {
        var services=new ServiceCollection(); services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddScoped<EmailService>();services.AddHostedService<AusenciasTurnosWorker>();
        TestComposition.ReplaceServices(services,Run);
        Assert.DoesNotContain(services,d=>d.ImplementationType==typeof(AusenciasTurnosWorker));
        using var provider=services.BuildServiceProvider();
        Assert.IsType<CapturedEmail>(provider.GetRequiredService<EmailService>());
    }
    [Fact] public void GeneratesSixDistinctCredentialsWithoutPersistence()
    {
        var credentials=E2EAccounts.Generate();
        Assert.Equal(6,credentials.Length);Assert.Equal(6,credentials.Select(x=>x.Username).Distinct().Count());
        Assert.Equal(6,credentials.Select(x=>x.Password).Distinct().Count());
        Assert.All(credentials,c=>Assert.True(c.Password.Length<72 && c.Password.Contains('!')));
    }
    [Fact] public async Task PreparationRequiresExplicitAuthorizationBeforeSql()
    {
        var target=E2ETarget.Parse(Run,Connection("MecaniCar360_E2E_"+Run),"https://localhost:7275");
        await Assert.ThrowsAsync<InvalidOperationException>(()=>E2EAccounts.PrepareAsync(target,false));
    }
    [Fact] public async Task CapturedTransportNeverSendsSmtp()
    {
        var configuration=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["Smtp:Host"]="invalid.example",["Smtp:Port"]="1",["Smtp:User"]="fixture@example.invalid",["Smtp:Password"]="not-a-real-secret"
        }).Build();
        var mail=new CapturedEmail(configuration);
        var method=typeof(EmailService).GetMethod("EnviarCorreoAsync",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
        await (Task)method.Invoke(mail,new object[]{"destination@example.invalid","Fixture","No secrets",true})!;
        Assert.Equal(1,mail.Count);
    }
    [Theory]
    [InlineData(null)] [InlineData("CATALOGOS")] [InlineData("")]
    public void RequiresPersistedPurpose(string? purpose)
    {
        var target=E2ETarget.Parse(Run,Connection("MecaniCar360_E2E_"+Run),"https://localhost:7275");
        Assert.Throws<InvalidOperationException>(()=>target.ValidateMarker(E2ETarget.Server,target.Database,Run,purpose));
    }
    [Fact] public void RejectsWrongPersistedRun()
    {
        var target=E2ETarget.Parse(Run,Connection("MecaniCar360_E2E_"+Run),"https://localhost:7275");
        Assert.Throws<InvalidOperationException>(()=>target.ValidateMarker(E2ETarget.Server,target.Database,"other","E2E"));
    }
    [Theory]
    [InlineData("Encrypt=False")]
    [InlineData("Enlist=True")]
    [InlineData("MultipleActiveResultSets=True")]
    [InlineData("User ID=fixture;Password=fixture")]
    public void RejectsUnsafeConnectionOptions(string suffix)
    {
        Assert.Throws<InvalidOperationException>(()=>E2ETarget.Parse(Run,Connection("MecaniCar360_E2E_"+Run)+";"+suffix,"https://localhost:7275"));
    }
    private sealed class StopBeforeDatabase : Exception { }
    [Fact] public void CompositionUsesRealApplicationAndStopsBeforeDatabase()
    {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root != null && !File.Exists(Path.Combine(root.FullName,"MecaniCar360.csproj"))) root=root.Parent;
        Assert.NotNull(root);
        Assert.Throws<StopBeforeDatabase>(()=>MecaniCar360.Program.CrearAplicacion(
            new[]{"--environment","E2E","--applicationName","MecaniCar360","--contentRoot",root!.FullName},builder=>{
                Assert.Equal("MecaniCar360",builder.Environment.ApplicationName);
                Assert.Equal("E2E",builder.Environment.EnvironmentName);
                Microsoft.AspNetCore.Hosting.HostingAbstractionsWebHostBuilderExtensions.UseUrls(builder.WebHost,"https://localhost:7275");
                Microsoft.AspNetCore.Hosting.HostingAbstractionsWebHostBuilderExtensions.UseWebRoot(builder.WebHost,Path.Combine(root.FullName,"wwwroot"));
                TestComposition.ReplaceServices(builder.Services,Run);
                Assert.DoesNotContain(builder.Services,d=>d.ImplementationType==typeof(AusenciasTurnosWorker));
                throw new StopBeforeDatabase();
            }));
    }
}
