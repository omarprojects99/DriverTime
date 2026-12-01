using DriverTime.Domain;
using System.Net.Mail;

namespace DriverTime.Application;

public sealed class ManagerService(
    ICurrentUser currentUser,
    IManagerRepository repository,
    TimeProvider timeProvider,
    IGeocodingService geocodingService,
    GeocodingSettings geocodingSettings) : IManagerService
{
    public async Task<IReadOnlyList<ManagerDriverDto>> GetDriversAsync(
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        return await repository.GetDriversAsync(restaurantId, cancellationToken);
    }

    public async Task<ManagerDriverDto> CreateDriverAsync(
        CreateDriverRequest request,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        var name = RequiredText(request.Name, "Driver name", 200);
        var email = RequiredText(request.Email, "Email", 256);
        ValidateEmail(email);
        if (string.IsNullOrWhiteSpace(request.InitialPassword))
        {
            throw new ApplicationValidationException(ApplicationErrorCode.InitialPasswordRequired, nameof(request));
        }

        return await repository.CreateDriverAsync(
            restaurantId,
            name,
            email,
            request.InitialPassword,
            cancellationToken);
    }

    public async Task UpdateDriverNameAsync(
        Guid driverId,
        string name,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        name = RequiredText(name, "Driver name", 200);
        if (!await repository.UpdateDriverNameAsync(restaurantId, driverId, name, cancellationToken))
        {
            throw NotFound("Driver");
        }
    }

    public async Task SetDriverActiveAsync(
        Guid driverId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        if (!await repository.SetDriverActiveAsync(restaurantId, driverId, isActive, cancellationToken))
        {
            throw NotFound("Driver");
        }
    }

    public async Task<IReadOnlyList<ManagerOrderDto>> GetTodayOrdersAsync(
        OrderStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        var nowUtc = timeProvider.GetUtcNow();
        var startUtc = new DateTimeOffset(nowUtc.UtcDateTime.Date, TimeSpan.Zero);
        return await repository.GetOrdersAsync(
            restaurantId,
            startUtc,
            startUtc.AddDays(1),
            status,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ActiveDriverOption>> GetActiveDriversAsync(
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        return await repository.GetActiveDriversAsync(restaurantId, cancellationToken);
    }

    public async Task<AddressSuggestionsResult> GetAddressSuggestionsAsync(
        string address,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        address = address?.Trim() ?? string.Empty;
        if (address.Length < 3)
        {
            return new AddressSuggestionsResult([], null);
        }

        var restaurant = await repository.FindRestaurantAsync(restaurantId, cancellationToken)
            ?? throw NotFound("Restaurant");
        var result = await geocodingService.GetSuggestionsAsync(
            address,
            geocodingSettings.CountryCode,
            new GeoCoordinate(restaurant.Latitude, restaurant.Longitude),
            cancellationToken);
        return result with { Suggestions = result.Suggestions.Take(5).ToArray() };
    }

    public async Task<OrderLocationResult> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        ValidateOrderDetails(request.Address, request.Notes, request.Latitude, request.Longitude);
        var (latitude, longitude, geocodingResult) = await ResolveOrderLocationAsync(
            restaurantId,
            request.Address,
            request.Latitude,
            request.Longitude,
            cancellationToken);

        var order = new Order
        {
            Id = Guid.NewGuid(),
            RestaurantId = restaurantId,
            Address = request.Address.Trim(),
            Notes = NormalizeNotes(request.Notes),
            Latitude = latitude,
            Longitude = longitude,
            CreatedAtUtc = timeProvider.GetUtcNow(),
            Status = OrderStatus.New
        };

        if (request.AssignedDriverId is Guid driverId)
        {
            await RequireActiveDriverAsync(restaurantId, driverId, cancellationToken);
            order.AssignDriver(driverId);
        }

        await repository.AddOrderAsync(order, cancellationToken);
        return new OrderLocationResult(order.Id, geocodingResult.Succeeded, geocodingResult.FailureCategory);
    }

    public async Task<OrderLocationResult> UpdateOrderAsync(
        Guid orderId,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        ValidateOrderDetails(request.Address, request.Notes, request.Latitude, request.Longitude);
        var order = await RequireOrderAsync(restaurantId, orderId, cancellationToken);
        var (latitude, longitude, geocodingResult) = await ResolveOrderLocationAsync(
            restaurantId,
            request.Address,
            request.Latitude,
            request.Longitude,
            cancellationToken);
        order.UpdateDetails(
            request.Address.Trim(),
            NormalizeNotes(request.Notes),
            latitude,
            longitude);
        await repository.SaveChangesAsync(cancellationToken);
        return new OrderLocationResult(order.Id, geocodingResult.Succeeded, geocodingResult.FailureCategory);
    }

    public async Task AssignOrderDriverAsync(
        Guid orderId,
        Guid? driverId,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        var order = await RequireOrderAsync(restaurantId, orderId, cancellationToken);
        if (driverId is Guid assignedDriverId)
        {
            await RequireActiveDriverAsync(restaurantId, assignedDriverId, cancellationToken);
        }

        order.AssignDriver(driverId);
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task CancelOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        var order = await RequireOrderAsync(restaurantId, orderId, cancellationToken);
        order.Cancel();
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task<RestaurantSettingsDto> GetRestaurantSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        var restaurant = await repository.FindRestaurantAsync(restaurantId, cancellationToken)
            ?? throw NotFound("Restaurant");
        return new RestaurantSettingsDto(
            restaurant.Name,
            restaurant.Latitude,
            restaurant.Longitude,
            restaurant.NextOrderPrepMinutes);
    }

    public async Task UpdateRestaurantSettingsAsync(
        UpdateRestaurantSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        var restaurantId = await GetManagerRestaurantIdAsync();
        var name = RequiredText(request.Name, "Restaurant name", 200);
        ValidateCoordinates(request.Latitude, request.Longitude);
        if (request.NextOrderPrepMinutes is < 1 or > 60)
        {
            throw new ApplicationRangeException(
                ApplicationErrorCode.PreparationMinutesOutOfRange,
                nameof(request));
        }

        var restaurant = await repository.FindRestaurantAsync(restaurantId, cancellationToken)
            ?? throw NotFound("Restaurant");
        restaurant.Name = name;
        restaurant.Latitude = request.Latitude;
        restaurant.Longitude = request.Longitude;
        restaurant.NextOrderPrepMinutes = request.NextOrderPrepMinutes;
        await repository.SaveChangesAsync(cancellationToken);
    }

    private async Task<Guid> GetManagerRestaurantIdAsync()
    {
        var user = await currentUser.GetCurrentUserAsync();
        if (!string.Equals(user.Role, AppRoles.Manager, StringComparison.Ordinal))
        {
            throw new ApplicationAuthorizationException(ApplicationErrorCode.ManagerRoleRequired);
        }

        return user.RestaurantId
            ?? throw new ApplicationAuthorizationException(ApplicationErrorCode.ManagerRestaurantAssignmentMissing);
    }

    private async Task<Order> RequireOrderAsync(
        Guid restaurantId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        await repository.FindOrderAsync(restaurantId, orderId, cancellationToken)
        ?? throw NotFound("Order");

    private async Task RequireActiveDriverAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken)
    {
        if (await repository.FindActiveDriverAsync(restaurantId, driverId, cancellationToken) is null)
        {
            throw new ApplicationRuleException(ApplicationErrorCode.SelectedDriverInactive);
        }
    }

    private async Task<(double? Latitude, double? Longitude, GeocodingResult Result)> ResolveOrderLocationAsync(
        Guid restaurantId,
        string address,
        double? latitude,
        double? longitude,
        CancellationToken cancellationToken)
    {
        if (latitude.HasValue && longitude.HasValue)
        {
            return (
                latitude,
                longitude,
                new GeocodingResult(new GeoCoordinate(latitude.Value, longitude.Value), null));
        }

        var restaurant = await repository.FindRestaurantAsync(restaurantId, cancellationToken)
            ?? throw NotFound("Restaurant");
        var result = await geocodingService.GeocodeAsync(
            address.Trim(),
            geocodingSettings.CountryCode,
            new GeoCoordinate(restaurant.Latitude, restaurant.Longitude),
            cancellationToken);
        return result.Coordinate is null
            ? (null, null, result)
            : (result.Coordinate.Latitude, result.Coordinate.Longitude, result);
    }

    private static void ValidateOrderDetails(
        string address,
        string? notes,
        double? latitude,
        double? longitude)
    {
        RequiredText(address, "Order address", 500);
        if (notes?.Length > 2000)
        {
            throw new ApplicationValidationException(ApplicationErrorCode.OrderNotesTooLong, nameof(notes));
        }

        ValidateOptionalCoordinates(latitude, longitude);
    }

    private static void ValidateOptionalCoordinates(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
        {
            throw new ApplicationValidationException(ApplicationErrorCode.BothCoordinatesRequired);
        }

        if (latitude is double lat && longitude is double lon)
        {
            ValidateCoordinates(lat, lon);
        }
    }

    private static void ValidateCoordinates(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
        {
            throw new ApplicationRangeException(ApplicationErrorCode.LatitudeOutOfRange, nameof(latitude));
        }

        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
        {
            throw new ApplicationRangeException(ApplicationErrorCode.LongitudeOutOfRange, nameof(longitude));
        }
    }

    private static string RequiredText(string? value, string field, int maxLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ApplicationValidationException(ApplicationErrorCode.RequiredField, null, field);
        }

        if (normalized.Length > maxLength)
        {
            throw new ApplicationValidationException(ApplicationErrorCode.FieldTooLong, null, field, maxLength);
        }

        return normalized;
    }

    private static string? NormalizeNotes(string? notes) =>
        string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    private static void ValidateEmail(string email)
    {
        try
        {
            if (!string.Equals(new MailAddress(email).Address, email, StringComparison.OrdinalIgnoreCase))
            {
                throw new ApplicationValidationException(ApplicationErrorCode.InvalidEmailAddress, nameof(email));
            }
        }
        catch (FormatException)
        {
            throw new ApplicationValidationException(ApplicationErrorCode.InvalidEmailAddress, nameof(email));
        }
    }

    private static KeyNotFoundException NotFound(string entity) =>
        new ApplicationNotFoundException(ApplicationErrorCode.EntityNotFound, entity);
}
