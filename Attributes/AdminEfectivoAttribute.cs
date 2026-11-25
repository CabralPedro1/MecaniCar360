using System.Security.Claims;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MecaniCar360.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class AdminEfectivoAttribute : Attribute, IAsyncAuthorizationFilter
{
    public Task OnAuthorizationAsync(AuthorizationFilterContext context) =>
        VerificarAsync(context, id => context.HttpContext.RequestServices
            .GetRequiredService<PermisoService>().EsAdministradorAsync(id));

    internal static async Task VerificarAsync(AuthorizationFilterContext context, Func<int, Task<bool>> administrador)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            context.Result = new ChallengeResult();
        else if (!int.TryParse(context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ||
            !await administrador(id))
            context.Result = new ForbidResult();
    }
}
