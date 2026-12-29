using SeaPowerKeel.Discovery;
using Xunit;

namespace SeaPowerKeel.Tests.Discovery;

public class SteamWebTests
{
    [Theory]
    [InlineData("https://images.steamusercontent.com/ugc/1/A/?imw=637", true)]
    [InlineData("http://images.steamusercontent.com/a", false)]
    [InlineData("https://steamusercontent.com.example.com/a", false)]
    [InlineData("https://example.com/x.jpg", false)]
    public void Only_Steams_own_pictures_over_https_count(string url, bool picture) => Assert.Equal(picture, SteamWeb.IsPicture(url));
}
