namespace DriverTime.Application;

public interface ICurrentUser
{
    Task<CurrentUserInfo> GetCurrentUserAsync();
}
