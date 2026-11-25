using System.Reflection;
using Microsoft.Data.SqlClient;
using Xunit;

namespace MecaniCar360.Concurrency;

// No SQL, environment mutation, fixture creation or claim acquisition.
public sealed class CatalogosInfrastructureTests
{
    [Theory]
    [InlineData("Catalogos_SeleccionInformativaExacta",1)]
    [InlineData("Catalogos_VehiculoTresCombinaciones",3)]
    [InlineData("Catalogos_CheckRechazaSQL",6)]
    [InlineData("Catalogos_CompatibilidadRestriccionesSQL",3)]
    [InlineData("Catalogos_CompatibilidadConcurrente",2)]
    [InlineData("Catalogos_CompatibilidadAuditoriaRollback",2)]
    [InlineData("Catalogos_CompatibilidadExigeAdminEfectivo",4)]
    [InlineData("Catalogos_VehiculoAnteriorConservado",1)]
    [InlineData("Catalogos_PresupuestoManualMixtoStockFactura",2)]
    public void CampaignMetadataHasExactVariantsAndExclusiveTraits(string method,int count)
    {
        var m=typeof(SqlConcurrencyTests).GetMethod(method)!;
        Assert.NotNull(m);
        Assert.Equal(count,m.GetCustomAttributes<InlineDataAttribute>().Count());
        Assert.NotNull(m.GetCustomAttribute<SqlConcurrencyTheoryAttribute>());
        var traits=m.GetCustomAttributesData().Where(a=>a.AttributeType==typeof(TraitAttribute))
            .Select(a=>(a.ConstructorArguments[0].Value,a.ConstructorArguments[1].Value)).ToArray();
        Assert.Contains(((object)"Category",(object)"SqlConcurrency"),traits);
        Assert.Contains(((object)"Security",(object)"CATALOGOS"),traits);
    }
    [Theory]
    [InlineData("main")] [InlineData("otherRun")] [InlineData("server")]
    [InlineData("credentials")] [InlineData("enlist")] [InlineData("mars")]
    public void GuardRejectsUnsafeTargetsBeforeConnecting(string fault)
    {
        const string run="c968d4d8ac84438f8a6ce0f5db746d51";
        var cs=new SqlConnectionStringBuilder {
            DataSource=IsolatedDatabaseGuard.Server,InitialCatalog=IsolatedDatabaseGuard.Prefix+run,
            IntegratedSecurity=true,Encrypt=true,TrustServerCertificate=true,Enlist=false };
        switch(fault)
        {
            case "main": cs.InitialCatalog="MecaniCar360"; break;
            case "otherRun": cs.InitialCatalog=IsolatedDatabaseGuard.Prefix+"11111111111111111111111111111111"; break;
            case "server": cs.DataSource="localhost"; break;
            case "credentials": cs.IntegratedSecurity=false; cs.UserID="fixture"; break;
            case "enlist": cs.Enlist=true; break;
            case "mars": cs.MultipleActiveResultSets=true; break;
        }
        var constructor=typeof(IsolatedDatabaseGuard).GetConstructors(BindingFlags.NonPublic|BindingFlags.Instance).Single();
        var ex=Assert.Throws<TargetInvocationException>(()=>constructor.Invoke(new object[]{cs.ConnectionString,run}));
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }
}
