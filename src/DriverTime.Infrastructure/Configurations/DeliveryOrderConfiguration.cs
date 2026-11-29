using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class DeliveryOrderConfiguration : IEntityTypeConfiguration<DeliveryOrder>
{
    public void Configure(EntityTypeBuilder<DeliveryOrder> builder)
    {
        builder.HasKey(deliveryOrder => new { deliveryOrder.DeliveryId, deliveryOrder.OrderId });
        builder.Property(deliveryOrder => deliveryOrder.StopNumber).IsRequired();
        builder.Property(deliveryOrder => deliveryOrder.PreviousOrderStatus)
            .HasConversion<string>()
            .HasMaxLength(32);
        builder.HasIndex(deliveryOrder => new { deliveryOrder.DeliveryId, deliveryOrder.StopNumber }).IsUnique();
        builder.HasOne<Delivery>()
            .WithMany()
            .HasForeignKey(deliveryOrder => deliveryOrder.DeliveryId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(deliveryOrder => deliveryOrder.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
