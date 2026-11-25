using MecaniCar360.E2E;
using Xunit;
namespace MecaniCar360.Tests;
public class E2EPackageTests
{
    [Fact] public void PackagedViewsNeedNoRazorSourceFiles()
    {
        var root=Path.Combine(Path.GetTempPath(),"mc360-package-"+Guid.NewGuid().ToString("N"));
        try {
            foreach(var f in new[]{"css","js","lib"}) Directory.CreateDirectory(Path.Combine(root,"wwwroot",f));
            E2EPackage.Verify(root);
        } finally {if(Directory.Exists(root))Directory.Delete(root,true);}
    }
    [Fact] public void MissingStaticAssetsRejectPackageBeforeSql() =>
        Assert.Throws<InvalidOperationException>(()=>E2EPackage.Verify(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))));
}