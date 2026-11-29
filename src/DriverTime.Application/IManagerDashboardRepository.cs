namespace DriverTime.Application;

public interface IManagerDashboardRepository
{
    Task<ManagerDashboardRepositorySnapshot?> GetLiveSnapshotAsync(
        Guid restaurantId,
        CancellationToken cancellationToken);
}
