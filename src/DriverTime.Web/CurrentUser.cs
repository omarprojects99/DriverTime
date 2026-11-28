using System.Security.Claims;
using DriverTime.Application;
using DriverTime.Infrastructure.Identity;
using Microsoft.AspNetCore.Components.Authorization;

namespace DriverTime.Web;

public sealed class CurrentUser(AuthenticationStateProvider authenticationStateProvider)
    : ICurrentUser
{
    public async Task<CurrentUserInfo> GetCurrentUserAsync()
    {
        var authenticationState = await authenticationStateProvider.GetAuthenticationStateAsync();
        var principal = authenticationState.User;
        var role = principal.FindFirst(ClaimTypes.Role)?.Value;

        return new CurrentUserInfo(
            principal.FindFirst(ClaimTypes.NameIdentifier)?.Value,
            RestaurantIdClaimParser.Parse(
                principal.FindFirst(ApplicationUserClaimsPrincipalFactory.RestaurantIdClaimType)?.Value),
            role);
    }
}
