using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Address).IsRequired().HasMaxLength(500);
        builder.Property(order => order.RestaurantId).IsRequired();
        builder.Property(order => order.Notes).HasMaxLength(2000);
        builder.Property(order => order.AssignedDriverId);
        builder.Property(order => order.CreatedAtUtc).IsRequired();
        builder.Property(order => order.Status).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(order => order.RestaurantId);
        builder.HasOne<Restaurant>()
            .WithMany()
            .HasForeignKey(order => order.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Driver>()
            .WithMany()
            .HasForeignKey(order => order.AssignedDriverId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
