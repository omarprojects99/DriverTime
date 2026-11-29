using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using DriverTime.Application;

namespace DriverTime.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IManagerRepository, ManagerRepository>();
        services.AddScoped<IDriverRepository, DriverRepository>();
        services.AddScoped<IManagerDashboardRepository, ManagerDashboardRepository>();
        services.AddScoped<ILocationPointRetentionRepository, LocationPointRetentionRepository>();
        services.AddScoped<ILocationPointRetentionService, LocationPointRetentionService>();
        services.AddSingleton<ILocationBroadcaster, InMemoryLocationBroadcaster>();
        return services;
    }
}
