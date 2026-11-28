using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class RestaurantConfiguration : IEntityTypeConfiguration<Restaurant>
{
    public void Configure(EntityTypeBuilder<Restaurant> builder)
    {
        builder.HasKey(restaurant => restaurant.Id);
        builder.Property(restaurant => restaurant.Id).IsRequired();
        builder.Property(restaurant => restaurant.Name).IsRequired().HasMaxLength(200);
        builder.Property(restaurant => restaurant.NextOrderPrepMinutes).IsRequired().HasDefaultValue(8);
    }
}
