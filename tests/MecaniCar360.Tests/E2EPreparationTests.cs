using MecaniCar360.E2E;
using Xunit;
namespace MecaniCar360.Tests;
public class E2EPreparationTests
{
    [Fact] public void DedicatedIdentityIsFixedAndNotManifestControlled() =>
        Assert.Equal(@"BOOK-JKTL5UI49E\MC360E2ERunner",E2EPreflight.Runner);
    [Fact] public void OldConcurrencyIdentityIsRejected() =>
        Assert.Throws<InvalidOperationException>(()=>E2EPreflight.ValidateSession(
            @"BOOK-JKTL5UI49E\MC360Runner",@"BOOK-JKTL5UI49E\MC360Runner","preparer","PREPARED"));
    private static readonly string[] Command=["prepare-e2e","--confirm-create-isolated","--confirm-grant-host"];
    [Theory]
    [InlineData(null,"0","0","0")]
    [InlineData("0","0","0","0")]
    [InlineData("1","1","0","0")]
    [InlineData("1","0","1","0")]
    [InlineData("1","0","0","1")]
    [InlineData("1",null,"0","0")]
    public void MissingConsentOrEnabledExecutionRejectsBeforeSql(string? prepare,string? execute,string? concurrency,string? integration) =>
        Assert.False(E2EPreparationConsent.IsAuthorized(Command,prepare,execute,concurrency,integration));
    [Fact] public void RequiresBothConfirmations() =>
        Assert.False(E2EPreparationConsent.IsAuthorized(["prepare-e2e","--confirm-create-isolated"],"1","0","0","0"));
    [Fact] public void RejectsExtraTargetArgument() =>
        Assert.False(E2EPreparationConsent.IsAuthorized([..Command,"MecaniCar360"],"1","0","0","0"));
    [Fact] public void ExplicitPreparationDoesNotEnableTests() =>
        Assert.True(E2EPreparationConsent.IsAuthorized(Command,"1","0","0","0"));
    [Theory]
    [InlineData("other","PREPARED",true)]
    [InlineData(null,"PREPARED",false)]
    [InlineData("","PREPARED",false)]
    [InlineData("other","PREPARING",false)]
    [InlineData("other",null,false)]
    [InlineData(E2EPreflight.Runner,"PREPARED",false)]
    public void RequiresCompletedPreparationByDifferentIdentity(string? preparer,string? state,bool valid)
    {
        var ex=Record.Exception(()=>E2EPreflight.ValidateSession(E2EPreflight.Runner,E2EPreflight.Runner,preparer,state));
        if(valid) Assert.Null(ex); else Assert.IsType<InvalidOperationException>(ex);
    }
    [Theory]
    [InlineData("other",E2EPreflight.Runner)]
    [InlineData(E2EPreflight.Runner,"other")]
    public void ImpersonationIsNotRealLoginEvidence(string original,string effective) =>
        Assert.Throws<InvalidOperationException>(()=>E2EPreflight.ValidateSession(original,effective,"preparer","PREPARED"));
}