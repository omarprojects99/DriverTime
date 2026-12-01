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
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is required. Set ConnectionStrings__DefaultConnection.");
        }

        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IManagerRepository, ManagerRepository>();
        services.AddScoped<IDriverRepository, DriverRepository>();
        services.AddScoped<IManagerDashboardRepository, ManagerDashboardRepository>();
        services.AddScoped<IDeliveryEtaRepository, DeliveryEtaRepository>();
        services.AddScoped<ILocationPointRetentionRepository, LocationPointRetentionRepository>();
        services.AddScoped<ILocationPointRetentionService, LocationPointRetentionService>();
        services.AddSingleton<ILocationBroadcaster, InMemoryLocationBroadcaster>();
        services.AddSingleton<OpenRouteServiceRequestGate>();
        services.AddSingleton<IOpenRouteServiceRequestGate>(provider =>
            provider.GetRequiredService<OpenRouteServiceRequestGate>());
        services.AddSingleton<OpenRouteServiceRouteCache>();
        services.AddSingleton<OpenRouteServiceGeocodingCache>();
        services.AddHttpClient<OpenRouteServiceClient>(client =>
        {
            client.BaseAddress = OpenRouteServiceClient.CreateBaseAddress(configuration);
            client.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddTransient<IRouteService>(provider =>
            provider.GetRequiredService<OpenRouteServiceClient>());
        services.AddTransient<IGeocodingService>(provider =>
            provider.GetRequiredService<OpenRouteServiceClient>());
        return services;
    }
}
