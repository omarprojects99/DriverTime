using Microsoft.AspNetCore.Identity;

namespace DriverTime.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public Guid? RestaurantId { get; set; }
}
