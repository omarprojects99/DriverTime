using DriverTime.Application;
using Xunit;

namespace DriverTime.Tests;

public class RoleHomePageTests
{
    [Theory]
    [InlineData(AppRoles.Manager, "/manager")]
    [InlineData(AppRoles.Driver, "/driver")]
    public void For_RecognizedRole_ReturnsRoleHomePage(string role, string expectedPath)
    {
        Assert.Equal(expectedPath, RoleHomePage.For(role));
    }

    [Fact]
    public void For_UnknownRole_ReturnsNull()
    {
        Assert.Null(RoleHomePage.For("Unknown"));
    }
}
