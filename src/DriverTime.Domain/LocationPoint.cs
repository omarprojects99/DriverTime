namespace DriverTime.Domain;

public class LocationPoint
{
    public Guid Id { get; set; }

    public Guid DriverId { get; set; }

    public Guid DeliveryId { get; set; }

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public DateTimeOffset TimestampUtc { get; set; }
}
