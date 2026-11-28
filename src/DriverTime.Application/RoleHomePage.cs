namespace DriverTime.Application;

public static class RoleHomePage
{
    public static string? For(string? role) => role switch
    {
        AppRoles.Manager => "/manager",
        AppRoles.Driver => "/driver",
        _ => null
    };
}
