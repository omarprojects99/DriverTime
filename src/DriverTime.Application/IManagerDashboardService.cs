namespace DriverTime.Application;

public interface IManagerDashboardService
{
    Task<ManagerDashboardSnapshotDto> GetLiveSnapshotAsync(
        CancellationToken cancellationToken = default);
}
