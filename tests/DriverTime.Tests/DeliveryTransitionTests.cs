using DriverTime.Domain;
using Xunit;

namespace DriverTime.Tests;

public class DeliveryTransitionTests
{
    private static readonly DateTimeOffset StartedAtUtc =
        new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MarkDelivered_FromActive_SetsDeliveryTimeAndStatus()
    {
        var delivery = CreateDelivery();
        var deliveredAtUtc = StartedAtUtc.AddMinutes(20);

        delivery.MarkDelivered(deliveredAtUtc);

        Assert.Equal(DeliveryStatus.Delivered, delivery.Status);
        Assert.Equal(deliveredAtUtc, delivery.DeliveredAtUtc);
    }

    [Fact]
    public void MarkReturned_AfterDelivery_CompletesDelivery()
    {
        var delivery = CreateDelivery();
        delivery.MarkDelivered(StartedAtUtc.AddMinutes(20));
        var returnedAtUtc = StartedAtUtc.AddMinutes(45);

        delivery.MarkReturned(returnedAtUtc);

        Assert.Equal(DeliveryStatus.Completed, delivery.Status);
        Assert.Equal(returnedAtUtc, delivery.ReturnedAtUtc);
    }

    [Fact]
    public void Cancel_FromActive_SetsCancelledStatus()
    {
        var delivery = CreateDelivery();

        delivery.Cancel();

        Assert.Equal(DeliveryStatus.Cancelled, delivery.Status);
    }

    [Theory]
    [InlineData(DeliveryStatus.Delivered)]
    [InlineData(DeliveryStatus.Completed)]
    [InlineData(DeliveryStatus.Cancelled)]
    public void MarkDelivered_FromNonActive_Throws(DeliveryStatus status)
    {
        var delivery = CreateDeliveryWithStatus(status);

        var exception = Assert.Throws<InvalidOperationException>(
            () => delivery.MarkDelivered(StartedAtUtc.AddMinutes(20)));

        Assert.Contains("only be marked delivered while Active", exception.Message);
    }

    [Theory]
    [InlineData(DeliveryStatus.Active)]
    [InlineData(DeliveryStatus.Completed)]
    [InlineData(DeliveryStatus.Cancelled)]
    public void MarkReturned_UnlessDelivered_Throws(DeliveryStatus status)
    {
        var delivery = CreateDeliveryWithStatus(status);

        var exception = Assert.Throws<InvalidOperationException>(
            () => delivery.MarkReturned(StartedAtUtc.AddMinutes(45)));

        Assert.Contains("only be marked returned after it is Delivered", exception.Message);
    }

    [Theory]
    [InlineData(DeliveryStatus.Delivered)]
    [InlineData(DeliveryStatus.Completed)]
    [InlineData(DeliveryStatus.Cancelled)]
    public void Cancel_FromNonActive_Throws(DeliveryStatus status)
    {
        var delivery = CreateDeliveryWithStatus(status);

        var exception = Assert.Throws<InvalidOperationException>(delivery.Cancel);

        Assert.Contains("only be cancelled while Active", exception.Message);
    }

    [Fact]
    public void MarkDelivered_WithNonUtcTimestamp_Throws()
    {
        var delivery = CreateDelivery();
        var localTimestamp = new DateTimeOffset(2026, 11, 28, 10, 20, 0, TimeSpan.FromHours(1));

        Assert.Throws<ArgumentException>(() => delivery.MarkDelivered(localTimestamp));
    }

    private static Delivery CreateDelivery() => new()
    {
        StartedAtUtc = StartedAtUtc
    };

    private static Delivery CreateDeliveryWithStatus(DeliveryStatus status)
    {
        var delivery = CreateDelivery();
        if (status == DeliveryStatus.Delivered)
        {
            delivery.MarkDelivered(StartedAtUtc.AddMinutes(20));
        }
        else
        {
            delivery.Status = status;
        }

        return delivery;
    }
}
