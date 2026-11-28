namespace DriverTime.Application;

public static class RestaurantIdClaimParser
{
    public static Guid? Parse(string? claimValue) =>
        Guid.TryParse(claimValue, out var restaurantId) ? restaurantId : null;
}
