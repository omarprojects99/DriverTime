namespace DriverTime.Domain;

public class Driver
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public Guid RestaurantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DriverStatus Status { get; set; } = DriverStatus.AtRestaurant;

    public bool IsActive { get; set; } = true;

    public void StartDelivery()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("An inactive driver cannot start a delivery.");
        }

        if (Status != DriverStatus.AtRestaurant)
        {
            throw new InvalidOperationException("The driver must be at the restaurant to start a delivery.");
        }

        Status = DriverStatus.OnDelivery;
    }

    public void MarkDelivered()
    {
        if (Status != DriverStatus.OnDelivery)
        {
            throw new InvalidOperationException("Only a driver on delivery can mark an order delivered.");
        }

        Status = DriverStatus.Returning;
    }

    public void MarkReturned()
    {
        if (Status != DriverStatus.Returning)
        {
            throw new InvalidOperationException("Only a returning driver can mark themselves back at the restaurant.");
        }

        Status = DriverStatus.AtRestaurant;
    }

    public void CancelDelivery()
    {
        if (Status != DriverStatus.OnDelivery)
        {
            throw new InvalidOperationException("Only a driver on delivery can cancel the delivery.");
        }

        Status = DriverStatus.AtRestaurant;
    }
}
