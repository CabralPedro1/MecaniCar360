using Microsoft.AspNetCore.Razor.Hosting;
namespace MecaniCar360.E2E;
public static class E2EPackage
{
    public static void Verify(string root)
    {
        var views=new RazorCompiledItemLoader().LoadItems(typeof(MecaniCar360.Program).Assembly)
            .Select(x=>x.Identifier).ToHashSet(StringComparer.Ordinal);
        if(!views.Contains("/Views/Account/Login.cshtml") || !views.Contains("/Views/Shared/_Layout.cshtml"))
            throw new InvalidOperationException("Compiled Razor unavailable.");
        foreach(var folder in new[]{"css","js","lib"})
            if(!Directory.Exists(Path.Combine(root,"wwwroot",folder)))
                throw new InvalidOperationException("Packaged static assets unavailable.");
    }
}