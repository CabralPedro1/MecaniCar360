using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Claims;

namespace MecaniCar360.Attributes
{
    [AttributeUsage(
        AttributeTargets.Method | AttributeTargets.Class,
        AllowMultiple = true,
        Inherited = true)]
    public class PermisoAttribute : Attribute, IAsyncAuthorizationFilter
    {
        private readonly string[] _patentes;

        public PermisoAttribute(string patente)
        {
            _patentes = new[] { patente };
        }

        // Alternativas funcionales (OR). Varios atributos separados siguen exigiendo todos.
        public PermisoAttribute(string patente, params string[] alternativas)
        {
            _patentes = new[] { patente }.Concat(alternativas).ToArray();
        }

        public async Task OnAuthorizationAsync(
            AuthorizationFilterContext context)
        {
            // =====================================
            // VERIFICAR AUTENTICACIÓN
            // =====================================

            if (context.HttpContext.User?.Identity?.IsAuthenticated != true)
            {
                context.Result =
                    new ChallengeResult();

                return;
            }


            // =====================================
            // OBTENER USUARIO
            // =====================================

            var claim =
                context.HttpContext.User
                    .FindFirst(
                        ClaimTypes.NameIdentifier);

            if (claim == null ||
                !int.TryParse(
                    claim.Value,
                    out int usuarioId))
            {
                context.Result =
                    new ForbidResult();

                return;
            }


            // =====================================
            // OBTENER SERVICIO
            // =====================================

            var permisoService =
                context.HttpContext
                    .RequestServices
                    .GetRequiredService<PermisoService>();


            // =====================================
            // VERIFICAR PATENTE
            // =====================================

            var tienePermiso =
                await permisoService
                    .TieneAlgunoAsync(
                        usuarioId,
                        _patentes);


            if (!tienePermiso)
            {
                try
                {
                    var rd = context.RouteData.Values;
                    await context.HttpContext.RequestServices.GetRequiredService<AuditoriaService>()
                        .RegistrarAccesoDenegadoAsync(usuarioId, $"{rd["controller"]}/{rd["action"]}", _patentes);
                }
                catch { /* la denegación se mantiene aunque falle la auditoría */ }
                context.Result =
                    new ForbidResult();

                return;
            }
        }
    }
}
