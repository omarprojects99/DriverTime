namespace DriverTime.Domain;

public class Order
{
    public Guid Id { get; set; }

    public Guid RestaurantId { get; set; }

    public string Address { get; set; } = string.Empty;

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public string? Notes { get; set; }

    public Guid? AssignedDriverId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ReadyAtUtc { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.New;

    public void UpdateDetails(string address, string? notes, double? latitude, double? longitude)
    {
        if (Status != OrderStatus.New)
        {
            throw new InvalidOperationException("Only New orders can be edited.");
        }

        Address = address;
        Notes = notes;
        Latitude = latitude;
        Longitude = longitude;
    }

    public void AssignDriver(Guid? driverId)
    {
        if (Status != OrderStatus.New)
        {
            throw new InvalidOperationException("A driver can only be assigned to a New order.");
        }

        AssignedDriverId = driverId;
    }

    public void MarkOnDelivery()
    {
        if (Status is not (OrderStatus.New or OrderStatus.Preparing or OrderStatus.Ready))
        {
            throw new InvalidOperationException($"A {Status} order cannot be started for delivery.");
        }

        Status = OrderStatus.OnDelivery;
    }

    public void MarkDelivered()
    {
        if (Status != OrderStatus.OnDelivery)
        {
            throw new InvalidOperationException("Only an order OnDelivery can be marked delivered.");
        }

        Status = OrderStatus.Delivered;
    }

    public void RestoreAfterCancelledDelivery(OrderStatus previousStatus)
    {
        if (Status != OrderStatus.OnDelivery ||
            previousStatus is not (OrderStatus.New or OrderStatus.Preparing or OrderStatus.Ready))
        {
            throw new InvalidOperationException("The order cannot be restored from its current delivery state.");
        }

        Status = previousStatus;
    }

    public void Cancel()
    {
        if (Status is OrderStatus.OnDelivery or OrderStatus.Delivered or OrderStatus.Cancelled)
        {
            throw new InvalidOperationException($"A {Status} order cannot be cancelled.");
        }

        Status = OrderStatus.Cancelled;
    }
}
