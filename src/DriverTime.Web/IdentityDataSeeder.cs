using DriverTime.Application;
using DriverTime.Domain;
using DriverTime.Infrastructure;
using DriverTime.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DriverTime.Web;

internal static class IdentityDataSeeder
{
    private static readonly Guid DemoRestaurantId =
        Guid.Parse("00000000-0000-0000-0000-000000000001");
    private const string ManagerEmail = "manager@drivertime.local";
    private const string DriverEmail = "driver@drivertime.local";

    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("IdentityDataSeeder");
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await SeedOnceAsync(services, configuration, environment);
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "Startup database initialization failed ({FailureCategory}) on attempt {Attempt}.",
                    exception.GetType().Name,
                    attempt);
                if (!DatabaseRetry.IsTransient(exception) || attempt >= 5)
                {
                    throw new InvalidOperationException(
                        "Startup database initialization failed. Verify database availability and deployment configuration.");
                }

                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    private static async Task SeedOnceAsync(
        IServiceProvider services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        await using var scope = services.CreateAsyncScope();
        var serviceProvider = scope.ServiceProvider;
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("IdentityDataSeeder");
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await EnsureRoleAsync(roleManager, AppRoles.Manager);
        await EnsureRoleAsync(roleManager, AppRoles.Driver);

        if (environment.IsProduction())
        {
            await BootstrapManagerAsync(serviceProvider);
            return;
        }

        if (!environment.IsDevelopment())
        {
            return;
        }

        var dbContext = serviceProvider.GetRequiredService<AppDbContext>();
        if (!await dbContext.Restaurants.AnyAsync(restaurant => restaurant.Id == DemoRestaurantId))
        {
            dbContext.Restaurants.Add(new Restaurant
            {
                Id = DemoRestaurantId,
                Name = "Demo Restaurant"
            });
            await dbContext.SaveChangesAsync();
        }

        var managerPassword = configuration["Seed:ManagerPassword"];
        var driverPassword = configuration["Seed:DriverPassword"];
        if (string.IsNullOrWhiteSpace(managerPassword) || string.IsNullOrWhiteSpace(driverPassword))
        {
            logger.LogWarning(
                "Demo user seeding skipped because Seed:ManagerPassword and/or Seed:DriverPassword are not configured.");
            return;
        }

        var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await EnsureUserAsync(
            userManager,
            ManagerEmail,
            managerPassword,
            DemoRestaurantId,
            AppRoles.Manager);
        var driver = await EnsureUserAsync(
            userManager,
            DriverEmail,
            driverPassword,
            DemoRestaurantId,
            AppRoles.Driver);

        if (!await dbContext.Drivers.AnyAsync(record => record.UserId == driver.Id))
        {
            dbContext.Drivers.Add(new Driver
            {
                UserId = driver.Id,
                RestaurantId = DemoRestaurantId,
                Name = "Demo Driver"
            });
            await dbContext.SaveChangesAsync();
        }
    }

    private static async Task BootstrapManagerAsync(IServiceProvider services)
    {
        var email = Environment.GetEnvironmentVariable("Bootstrap__ManagerEmail");
        var password = Environment.GetEnvironmentVariable("Bootstrap__ManagerPassword");
        var restaurantName = Environment.GetEnvironmentVariable("Bootstrap__RestaurantName");
        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(restaurantName))
        {
            return;
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await userManager.GetUsersInRoleAsync(AppRoles.Manager)).Count > 0)
        {
            return;
        }

        var dbContext = services.GetRequiredService<AppDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var existingUser = await userManager.FindByEmailAsync(email.Trim());
        if (existingUser is not null)
        {
            throw new InvalidOperationException(
                "The configured bootstrap manager email already belongs to a non-manager account.");
        }

        var restaurant = new Restaurant
        {
            Id = Guid.NewGuid(),
            Name = restaurantName.Trim()
        };
        dbContext.Restaurants.Add(restaurant);
        await dbContext.SaveChangesAsync();

        var manager = new ApplicationUser
        {
            UserName = email.Trim(),
            Email = email.Trim(),
            EmailConfirmed = true,
            RestaurantId = restaurant.Id
        };
        var createResult = await userManager.CreateAsync(manager, password);
        EnsureSucceeded(createResult, "creating the bootstrap manager");
        var roleResult = await userManager.AddToRoleAsync(manager, AppRoles.Manager);
        EnsureSucceeded(roleResult, "assigning the bootstrap manager role");
        await transaction.CommitAsync();
    }

    private static async Task EnsureRoleAsync(
        RoleManager<IdentityRole> roleManager,
        string roleName)
    {
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(roleName));
            EnsureSucceeded(result, $"creating role '{roleName}'");
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        Guid restaurantId,
        string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                RestaurantId = restaurantId,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(user, password);
            EnsureSucceeded(createResult, $"creating demo user '{email}'");
        }
        else if (user.RestaurantId != restaurantId)
        {
            user.RestaurantId = restaurantId;
            var updateResult = await userManager.UpdateAsync(user);
            EnsureSucceeded(updateResult, $"updating demo user '{email}'");
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            var roleResult = await userManager.AddToRoleAsync(user, role);
            EnsureSucceeded(roleResult, $"assigning role '{role}' to demo user '{email}'");
        }

        return user;
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(error => error.Description));
            throw new InvalidOperationException($"Identity seeding failed while {operation}: {errors}");
        }
    }
}
