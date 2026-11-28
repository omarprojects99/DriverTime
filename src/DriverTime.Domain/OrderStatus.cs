namespace DriverTime.Domain;

public enum OrderStatus
{
    New,
    Preparing,
    Ready,
    OnDelivery,
    Delivered,
    Cancelled
}
