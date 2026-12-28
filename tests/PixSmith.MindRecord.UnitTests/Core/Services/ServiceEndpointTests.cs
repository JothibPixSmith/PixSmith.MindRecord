using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.UnitTests.Core.Services;

public class ServiceEndpointTests
{
    [Theory]
    [InlineData("https://api.openai.com/v1", "https://api.openai.com/v1/audio/transcriptions")]
    [InlineData("https://api.openai.com/v1/", "https://api.openai.com/v1/audio/transcriptions")]
    [InlineData("  http://192.168.1.20:8000/v1  ", "http://192.168.1.20:8000/v1/audio/transcriptions")]
    [InlineData("http://whisper:9000", "http://whisper:9000/audio/transcriptions")]
    public void Resolve_AppendsPathBeneathBase(string baseUrl, string expected)
    {
        var endpoint = ServiceEndpoint.Create(baseUrl).Value;

        var resolved = endpoint.Resolve("/audio/transcriptions");

        resolved.ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:secret@example.com/v1")]
    [InlineData("https://example.com/v1?key=abc")]
    [InlineData("https://example.com/v1#x")]
    public void Create_InvalidAddress_Fails(string? url)
    {
        var result = ServiceEndpoint.Create(url);

        result.IsFailure.Should().BeTrue();
        result.Error!.Code.Should().Be(ErrorCodes.InvalidEndpoint);
    }

    [Fact]
    public void Create_Https_IsEncryptedWithoutWarning()
    {
        var endpoint = ServiceEndpoint.Create("https://api.openai.com/v1").Value;

        endpoint.IsEncrypted.Should().BeTrue();
        endpoint.SecurityWarning.Should().BeNull();
    }

    [Theory]
    [InlineData("http://localhost:8000/v1")]
    [InlineData("http://127.0.0.1:8000")]
    [InlineData("http://10.0.0.5")]
    [InlineData("http://172.20.1.1")]
    [InlineData("http://192.168.1.20:8000/v1")]
    [InlineData("http://100.101.102.103")]
    [InlineData("http://[fd12:3456::1]:8000")]
    [InlineData("http://[fe80::1]")]
    [InlineData("http://nas:9000")]
    [InlineData("http://nas.local:9000")]
    [InlineData("http://whisper.home.arpa")]
    public void Create_HttpOnHomeNetwork_WarnsAboutTrustedNetwork(string url)
    {
        var endpoint = ServiceEndpoint.Create(url).Value;

        endpoint.IsEncrypted.Should().BeFalse();
        endpoint.IsLocalNetwork.Should().BeTrue();
        endpoint.SecurityWarning.Should().Contain("network you trust");
    }

    [Theory]
    [InlineData("http://api.example.com/v1")]
    [InlineData("http://8.8.8.8")]
    [InlineData("http://172.32.0.1")]
    public void Create_HttpOnInternet_WarnsMoreStrongly(string url)
    {
        var endpoint = ServiceEndpoint.Create(url).Value;

        endpoint.IsLocalNetwork.Should().BeFalse();
        endpoint.SecurityWarning.Should().Contain("cross the internet in plain text");
    }
}
