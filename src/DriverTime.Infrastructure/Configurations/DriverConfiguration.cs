using DriverTime.Domain;
using DriverTime.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class DriverConfiguration : IEntityTypeConfiguration<Driver>
{
    public void Configure(EntityTypeBuilder<Driver> builder)
    {
        builder.HasKey(driver => driver.Id);
        builder.Property(driver => driver.UserId).IsRequired().HasMaxLength(450);
        builder.Property(driver => driver.RestaurantId).IsRequired();
        builder.Property(driver => driver.Name).IsRequired().HasMaxLength(200);
        builder.Property(driver => driver.Status).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(driver => driver.IsActive).IsRequired();
        builder.HasIndex(driver => driver.RestaurantId);
        builder.HasIndex(driver => driver.UserId).IsUnique();
        builder.HasOne<Restaurant>()
            .WithMany()
            .HasForeignKey(driver => driver.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(driver => driver.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
