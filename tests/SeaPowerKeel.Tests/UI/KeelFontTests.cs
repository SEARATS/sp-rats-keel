using SeaPowerKeel.UI;
using Xunit;

namespace SeaPowerKeel.Tests.UI;

public class KeelFontTests
{
    [Theory]
    [InlineData("Segoe UI", "segoeui.ttf", "tahoma.ttf")]
    [InlineData("Tahoma", "tahoma.ttf", "arial.ttf")]       // Proton
    [InlineData("Arial", "arial.ttf")]
    [InlineData("Segoe UI")]
    public void Takes_the_first_font_that_is_there(string face, params string[] files)
    {
        using var temp = new TempFolder();
        foreach (string file in files)
            temp.Write(file, "");

        Assert.Equal(face, KeelFont.Pick(temp.Path));
    }
}
