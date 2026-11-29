using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.HasKey(delivery => delivery.Id);
        builder.Property(delivery => delivery.DriverId).IsRequired();
        builder.Property(delivery => delivery.StartedAtUtc).IsRequired();
        builder.Property(delivery => delivery.EstimatedArrivalAtUtc);
        builder.Property(delivery => delivery.EstimatedReturnAtUtc);
        builder.Property(delivery => delivery.EtaLastCalculatedAtUtc);
        builder.Property(delivery => delivery.EtaCalculationStartedAtUtc);
        builder.Property(delivery => delivery.IsEstimateApproximate).IsRequired();
        builder.Property(delivery => delivery.Status).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.HasOne<Driver>()
            .WithMany()
            .HasForeignKey(delivery => delivery.DriverId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(delivery => delivery.DriverId)
            .IsUnique()
            .HasDatabaseName("IX_Deliveries_DriverId_Open")
            .HasFilter("\"Status\" IN ('Active', 'Delivered')");
    }
}
