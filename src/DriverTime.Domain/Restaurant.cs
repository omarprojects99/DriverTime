namespace DriverTime.Domain;

public class Restaurant
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public int NextOrderPrepMinutes { get; set; } = 8;
}
