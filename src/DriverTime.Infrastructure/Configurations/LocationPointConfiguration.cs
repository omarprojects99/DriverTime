using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class LocationPointConfiguration : IEntityTypeConfiguration<LocationPoint>
{
    public void Configure(EntityTypeBuilder<LocationPoint> builder)
    {
        builder.HasKey(locationPoint => locationPoint.Id);
        builder.Property(locationPoint => locationPoint.DriverId).IsRequired();
        builder.Property(locationPoint => locationPoint.DeliveryId).IsRequired();
        builder.Property(locationPoint => locationPoint.TimestampUtc).IsRequired();
        builder.HasIndex(locationPoint => new { locationPoint.DriverId, locationPoint.TimestampUtc });
        builder.HasOne<Driver>()
            .WithMany()
            .HasForeignKey(locationPoint => locationPoint.DriverId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Delivery>()
            .WithMany()
            .HasForeignKey(locationPoint => locationPoint.DeliveryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
