namespace DriverTime.Application;

public interface ILocationBroadcaster
{
    Task Publish(Guid restaurantId, DriverLocationUpdateDto update);

    IDisposable Subscribe(Guid restaurantId, Func<DriverLocationUpdateDto, Task> handler);
}
