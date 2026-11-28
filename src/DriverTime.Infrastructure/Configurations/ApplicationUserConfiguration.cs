using DriverTime.Domain;
using DriverTime.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DriverTime.Infrastructure.Configurations;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.HasIndex(user => user.RestaurantId);
        builder.HasOne<Restaurant>()
            .WithMany()
            .HasForeignKey(user => user.RestaurantId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
