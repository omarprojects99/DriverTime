namespace DriverTime.Domain;

public class Order
{
    public Guid Id { get; set; }

    public Guid RestaurantId { get; set; }

    public string Address { get; set; } = string.Empty;

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ReadyAtUtc { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.New;
}
