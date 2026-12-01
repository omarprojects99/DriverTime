using DriverTime.Application;
using DriverTime.Web.Resources;
using Microsoft.Extensions.Localization;

namespace DriverTime.Web;

public static class ApplicationErrorLocalizer
{
    public static string Localize(
        Exception exception,
        IStringLocalizer<SharedResources> text)
    {
        if (exception is not IApplicationError error)
        {
            return text[exception.Message];
        }

        return error.Code switch
        {
            ApplicationErrorCode.DriverMustFinishCurrentDelivery =>
                text["Finish or cancel the current delivery before starting another."],
            ApplicationErrorCode.PreviousOrderStatusUnavailable =>
                text["The order's previous status is unavailable; the delivery cannot be cancelled."],
            ApplicationErrorCode.LocationTimestampMustBeUtc =>
                text["The location timestamp must be UTC."],
            ApplicationErrorCode.LocationTimestampOutOfRange =>
                text["The location timestamp must be within 10 minutes in the past and 2 minutes in the future."],
            ApplicationErrorCode.LocationOnlyDuringActiveDelivery =>
                text["Location can only be recorded during an active delivery."],
            ApplicationErrorCode.DriverRoleRequired =>
                text["Driver access is required."],
            ApplicationErrorCode.DriverRestaurantAssignmentMissing =>
                text["The signed-in driver has no valid restaurant assignment."],
            ApplicationErrorCode.UserIsNotRestaurantDriver =>
                text["The signed-in user is not a driver in this restaurant."],
            ApplicationErrorCode.DriverAccountInactive =>
                text["This driver account is inactive."],
            ApplicationErrorCode.NoActiveDelivery =>
                text["There is no active delivery."],
            ApplicationErrorCode.ManagerRoleRequired =>
                text["Manager access is required."],
            ApplicationErrorCode.ManagerRestaurantAssignmentMissing =>
                text["The signed-in manager has no restaurant assigned."],
            ApplicationErrorCode.ManagerRestaurantNotFound =>
                text["The manager's restaurant was not found."],
            ApplicationErrorCode.InitialPasswordRequired =>
                text["An initial password is required."],
            ApplicationErrorCode.SelectedDriverInactive =>
                text["The selected driver is not active in this restaurant."],
            ApplicationErrorCode.OrderNotesTooLong =>
                text["Order notes cannot exceed 2000 characters."],
            ApplicationErrorCode.BothCoordinatesRequired =>
                text["Enter both latitude and longitude, or leave both blank."],
            ApplicationErrorCode.PreparationMinutesOutOfRange =>
                text["Preparation time must be between 1 and 60 minutes."],
            ApplicationErrorCode.LatitudeOutOfRange =>
                text["Latitude must be between -90 and 90."],
            ApplicationErrorCode.LongitudeOutOfRange =>
                text["Longitude must be between -180 and 180."],
            ApplicationErrorCode.RequiredField =>
                text["{0} is required.", FieldName(error.Arguments.ElementAtOrDefault(0)?.ToString(), text)],
            ApplicationErrorCode.FieldTooLong =>
                text["{0} cannot exceed {1} characters.",
                    FieldName(error.Arguments.ElementAtOrDefault(0)?.ToString(), text),
                    error.Arguments.ElementAtOrDefault(1) ?? 0],
            ApplicationErrorCode.InvalidEmailAddress =>
                text["Enter a valid email address."],
            ApplicationErrorCode.EntityNotFound =>
                text["The selected {0} was not found.",
                    EntityName(error.Arguments.ElementAtOrDefault(0)?.ToString(), text)],
            ApplicationErrorCode.AssignedOrderNotFound =>
                text["The selected order was not found or is not assigned to this driver."],
            _ => text["The requested operation could not be completed."]
        };
    }

    private static string FieldName(string? field, IStringLocalizer<SharedResources> text) =>
        field switch
        {
            "Driver name" => text["Driver name"],
            "Email" => text["Email"],
            "Order address" => text["Order address"],
            "Restaurant name" => text["Restaurant name"],
            _ => field ?? string.Empty
        };

    private static string EntityName(string? entity, IStringLocalizer<SharedResources> text) =>
        entity switch
        {
            "Driver" => text["Driver"],
            "Order" => text["Order"],
            "Restaurant" => text["Restaurant"],
            _ => text["item"]
        };
}
