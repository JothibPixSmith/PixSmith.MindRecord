using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.UnitTests.Core.Services;

public class ApiKeyTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FromString_Blank_ReturnsNull(string? value)
    {
        ApiKey.FromString(value).Should().BeNull();
    }

    [Fact]
    public void ToString_NeverShowsTheKey()
    {
        var key = ApiKey.FromString(" sk-secret ")!;

        key.ToString().Should().Be("***");
        key.Reveal().Should().Be("sk-secret");
    }
}
