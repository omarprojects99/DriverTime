namespace DriverTime.Application;

public interface ILocationBroadcaster
{
    Task Publish(Guid restaurantId, DriverLocationUpdateDto update);

    Task PublishAlert(Guid restaurantId, DeliveryEtaAlert alert);

    IDisposable Subscribe(Guid restaurantId, Func<DriverLocationUpdateDto, Task> handler);

    IDisposable SubscribeAlerts(Guid restaurantId, Func<DeliveryEtaAlert, Task> handler);
}
