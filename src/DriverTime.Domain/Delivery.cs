namespace DriverTime.Domain;

public class Delivery
{
    public Guid Id { get; set; }

    public Guid DriverId { get; set; }

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset? DeliveredAtUtc { get; set; }

    public DateTimeOffset? ReturnedAtUtc { get; set; }

    public DateTimeOffset? EstimatedArrivalAtUtc { get; set; }

    public DateTimeOffset? EstimatedReturnAtUtc { get; set; }

    public DateTimeOffset? EtaLastCalculatedAtUtc { get; set; }

    public DateTimeOffset? EtaCalculationStartedAtUtc { get; set; }

    public bool IsEstimateApproximate { get; set; }

    public DateTimeOffset? NextOrderAlertSentAtUtc { get; set; }

    public DeliveryStatus Status { get; set; } = DeliveryStatus.Active;

    public void MarkDelivered(DateTimeOffset deliveredAtUtc)
    {
        if (Status != DeliveryStatus.Active)
        {
            throw new InvalidOperationException(
                $"A delivery can only be marked delivered while Active; current status is {Status}.");
        }

        EnsureUtc(deliveredAtUtc, nameof(deliveredAtUtc));
        if (deliveredAtUtc < StartedAtUtc)
        {
            throw new ArgumentOutOfRangeException(
                nameof(deliveredAtUtc),
                "The delivery time cannot be earlier than the delivery start time.");
        }

        DeliveredAtUtc = deliveredAtUtc;
        Status = DeliveryStatus.Delivered;
    }

    public void MarkReturned(DateTimeOffset returnedAtUtc)
    {
        if (Status != DeliveryStatus.Delivered)
        {
            throw new InvalidOperationException(
                $"A delivery can only be marked returned after it is Delivered; current status is {Status}.");
        }

        EnsureUtc(returnedAtUtc, nameof(returnedAtUtc));
        if (returnedAtUtc < DeliveredAtUtc)
        {
            throw new ArgumentOutOfRangeException(
                nameof(returnedAtUtc),
                "The return time cannot be earlier than the delivery time.");
        }

        ReturnedAtUtc = returnedAtUtc;
        Status = DeliveryStatus.Completed;
    }

    public void Cancel()
    {
        if (Status != DeliveryStatus.Active)
        {
            throw new InvalidOperationException(
                $"A delivery can only be cancelled while Active; current status is {Status}.");
        }

        Status = DeliveryStatus.Cancelled;
    }

    private static void EnsureUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("The timestamp must be UTC (offset zero).", parameterName);
        }
    }
}
