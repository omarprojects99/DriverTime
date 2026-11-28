namespace DriverTime.Domain;

public class Driver
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public Guid RestaurantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DriverStatus Status { get; set; } = DriverStatus.AtRestaurant;

    public bool IsActive { get; set; } = true;
}
