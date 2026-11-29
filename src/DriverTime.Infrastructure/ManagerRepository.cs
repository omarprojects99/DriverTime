using DriverTime.Application;
using DriverTime.Domain;
using DriverTime.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DriverTime.Infrastructure;

public sealed class ManagerRepository(
    AppDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager) : IManagerRepository
{
    public async Task<IReadOnlyList<ManagerDriverDto>> GetDriversAsync(
        Guid restaurantId,
        CancellationToken cancellationToken)
    {
        return await (
            from driver in dbContext.Drivers.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on driver.UserId equals user.Id
            where driver.RestaurantId == restaurantId
            orderby driver.Name
            select new ManagerDriverDto(
                driver.Id,
                driver.Name,
                user.Email ?? string.Empty,
                driver.Status,
                driver.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<ManagerDriverDto> CreateDriverAsync(
        Guid restaurantId,
        string name,
        string email,
        string initialPassword,
        CancellationToken cancellationToken)
    {
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new InvalidOperationException("An account with that email already exists.");
        }

        var role = await roleManager.FindByNameAsync(AppRoles.Driver)
            ?? throw new InvalidOperationException("The Driver role has not been seeded.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            RestaurantId = restaurantId,
            EmailConfirmed = true,
            LockoutEnabled = true
        };

        var createResult = await userManager.CreateAsync(user, initialPassword);
        EnsureSucceeded(createResult);

        var roleResult = await userManager.AddToRoleAsync(user, role.Name!);
        EnsureSucceeded(roleResult);

        var driver = new Driver
        {
            UserId = user.Id,
            RestaurantId = restaurantId,
            Name = name,
            IsActive = true
        };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ManagerDriverDto(
            driver.Id,
            driver.Name,
            user.Email ?? email,
            driver.Status,
            driver.IsActive);
    }

    public async Task<bool> UpdateDriverNameAsync(
        Guid restaurantId,
        Guid driverId,
        string name,
        CancellationToken cancellationToken)
    {
        var driver = await dbContext.Drivers.FirstOrDefaultAsync(
            item => item.RestaurantId == restaurantId && item.Id == driverId,
            cancellationToken);
        if (driver is null)
        {
            return false;
        }

        driver.Name = name;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SetDriverActiveAsync(
        Guid restaurantId,
        Guid driverId,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var driver = await dbContext.Drivers.FirstOrDefaultAsync(
            item => item.RestaurantId == restaurantId && item.Id == driverId,
            cancellationToken);
        if (driver is null)
        {
            return false;
        }

        var user = await userManager.FindByIdAsync(driver.UserId)
            ?? throw new InvalidOperationException("The driver's account could not be found.");

        user.LockoutEnabled = true;
        DateTimeOffset? lockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
        var lockoutResult = await userManager.SetLockoutEndDateAsync(user, lockoutEnd);
        EnsureSucceeded(lockoutResult);

        driver.IsActive = isActive;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<ManagerOrderDto>> GetOrdersAsync(
        Guid restaurantId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        OrderStatus? status,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Orders
            .AsNoTracking()
            .Where(order =>
                order.RestaurantId == restaurantId &&
                order.CreatedAtUtc >= startUtc &&
                order.CreatedAtUtc < endUtc);

        if (status.HasValue)
        {
            query = query.Where(order => order.Status == status.Value);
        }

        return await query
            .OrderByDescending(order => order.CreatedAtUtc)
            .Select(order => new ManagerOrderDto(
                order.Id,
                order.Address,
                order.Latitude,
                order.Longitude,
                order.Notes,
                order.CreatedAtUtc,
                order.ReadyAtUtc,
                order.Status,
                order.AssignedDriverId,
                dbContext.Drivers
                    .Where(driver =>
                        driver.Id == order.AssignedDriverId &&
                        driver.RestaurantId == restaurantId)
                    .Select(driver => driver.Name)
                    .FirstOrDefault(),
                order.Latitude.HasValue && order.Longitude.HasValue))
            .ToListAsync(cancellationToken);
    }

    public Task<Order?> FindOrderAsync(
        Guid restaurantId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        dbContext.Orders.FirstOrDefaultAsync(
            order => order.RestaurantId == restaurantId && order.Id == orderId,
            cancellationToken);

    public Task<ActiveDriverOption?> FindActiveDriverAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken) =>
        dbContext.Drivers
            .AsNoTracking()
            .Where(driver =>
                driver.RestaurantId == restaurantId &&
                driver.Id == driverId &&
                driver.IsActive)
            .Select(driver => new ActiveDriverOption(driver.Id, driver.Name))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ActiveDriverOption>> GetActiveDriversAsync(
        Guid restaurantId,
        CancellationToken cancellationToken) =>
        await dbContext.Drivers
            .AsNoTracking()
            .Where(driver => driver.RestaurantId == restaurantId && driver.IsActive)
            .OrderBy(driver => driver.Name)
            .Select(driver => new ActiveDriverOption(driver.Id, driver.Name))
            .ToListAsync(cancellationToken);

    public async Task AddOrderAsync(Order order, CancellationToken cancellationToken)
    {
        dbContext.Orders.Add(order);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public Task<Restaurant?> FindRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken) =>
        dbContext.Restaurants.FirstOrDefaultAsync(
            restaurant => restaurant.Id == restaurantId,
            cancellationToken);

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = result.Errors
            .Select(error => error.Code switch
            {
                "DuplicateEmail" or "DuplicateUserName" =>
                    "An account with that email already exists.",
                "PasswordTooShort" =>
                    "The password is too short.",
                "PasswordRequiresDigit" =>
                    "The password must contain a digit.",
                "PasswordRequiresLower" =>
                    "The password must contain a lowercase letter.",
                "PasswordRequiresUpper" =>
                    "The password must contain an uppercase letter.",
                "PasswordRequiresNonAlphanumeric" =>
                    "The password must contain a non-alphanumeric character.",
                _ => error.Description
            })
            .Distinct();

        throw new InvalidOperationException(string.Join(" ", errors));
    }
}
