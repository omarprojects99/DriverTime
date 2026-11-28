using DriverTime.Application;
using Xunit;

namespace DriverTime.Tests;

public class RestaurantIdClaimParserTests
{
    [Fact]
    public void Parse_ValidGuidClaim_ReturnsRestaurantId()
    {
        var restaurantId = Guid.NewGuid();

        Assert.Equal(restaurantId, RestaurantIdClaimParser.Parse(restaurantId.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    public void Parse_MissingOrInvalidClaim_ReturnsNull(string? claimValue)
    {
        Assert.Null(RestaurantIdClaimParser.Parse(claimValue));
    }
}
