namespace DriverTime.Application;

public enum ApplicationErrorCode
{
    DriverMustFinishCurrentDelivery,
    PreviousOrderStatusUnavailable,
    LocationTimestampMustBeUtc,
    LocationTimestampOutOfRange,
    LocationOnlyDuringActiveDelivery,
    DriverRoleRequired,
    DriverRestaurantAssignmentMissing,
    UserIsNotRestaurantDriver,
    DriverAccountInactive,
    NoActiveDelivery,
    ManagerRoleRequired,
    ManagerRestaurantAssignmentMissing,
    ManagerRestaurantNotFound,
    InitialPasswordRequired,
    SelectedDriverInactive,
    OrderNotesTooLong,
    BothCoordinatesRequired,
    PreparationMinutesOutOfRange,
    LatitudeOutOfRange,
    LongitudeOutOfRange,
    RequiredField,
    FieldTooLong,
    InvalidEmailAddress,
    EntityNotFound,
    AssignedOrderNotFound
}

public interface IApplicationError
{
    ApplicationErrorCode Code { get; }
    IReadOnlyList<object?> Arguments { get; }
}

public sealed class ApplicationValidationException(
    ApplicationErrorCode code,
    string? paramName = null,
    params object?[] arguments)
    : ArgumentException(code.ToString(), paramName), IApplicationError
{
    public ApplicationErrorCode Code { get; } = code;
    public IReadOnlyList<object?> Arguments { get; } = arguments;
}

public sealed class ApplicationRuleException(
    ApplicationErrorCode code,
    params object?[] arguments)
    : InvalidOperationException(code.ToString()), IApplicationError
{
    public ApplicationErrorCode Code { get; } = code;
    public IReadOnlyList<object?> Arguments { get; } = arguments;
}

public sealed class ApplicationAuthorizationException(
    ApplicationErrorCode code,
    params object?[] arguments)
    : UnauthorizedAccessException(code.ToString()), IApplicationError
{
    public ApplicationErrorCode Code { get; } = code;
    public IReadOnlyList<object?> Arguments { get; } = arguments;
}

public sealed class ApplicationNotFoundException(
    ApplicationErrorCode code,
    params object?[] arguments)
    : KeyNotFoundException(code.ToString()), IApplicationError
{
    public ApplicationErrorCode Code { get; } = code;
    public IReadOnlyList<object?> Arguments { get; } = arguments;
}

public sealed class ApplicationRangeException(
    ApplicationErrorCode code,
    string paramName,
    params object?[] arguments)
    : ArgumentOutOfRangeException(paramName, code.ToString()), IApplicationError
{
    public ApplicationErrorCode Code { get; } = code;
    public IReadOnlyList<object?> Arguments { get; } = arguments;
}
