using DriverTime.Application;

namespace DriverTime.Web;

public sealed class RoleHomeRedirectMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path == "/" && context.User.Identity?.IsAuthenticated == true)
        {
            var destination = context.User.IsInRole(AppRoles.Manager)
                ? RoleHomePage.For(AppRoles.Manager)
                : context.User.IsInRole(AppRoles.Driver)
                    ? RoleHomePage.For(AppRoles.Driver)
                    : "/Account/AccessDenied";

            context.Response.Redirect(destination!);
            return;
        }

        await next(context);
    }
}
