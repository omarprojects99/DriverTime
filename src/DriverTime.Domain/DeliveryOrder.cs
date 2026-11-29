namespace DriverTime.Domain;

public class DeliveryOrder
{
    public Guid DeliveryId { get; set; }

    public Guid OrderId { get; set; }

    public int StopNumber { get; set; }

    public OrderStatus? PreviousOrderStatus { get; set; }
}
