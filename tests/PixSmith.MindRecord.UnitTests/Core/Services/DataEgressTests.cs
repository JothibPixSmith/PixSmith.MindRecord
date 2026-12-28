using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.UnitTests.Core.Services;

public class DataEgressTests
{
    [Fact]
    public void Label_NamesDataHostAndPurpose()
    {
        var egress = DataEgress.For(ServiceEndpoint.Create("https://api.openai.com/v1").Value, "the audio recording", "transcription");

        egress.Label.Should().Be("Sends the audio recording to api.openai.com for transcription.");
        egress.IsEncrypted.Should().BeTrue();
        egress.Warning.Should().BeNull();
    }

    [Fact]
    public void For_Http_CarriesPortAndWarning()
    {
        var egress = DataEgress.For(ServiceEndpoint.Create("http://192.168.1.20:8000/v1").Value, "the transcript", "summarising");

        egress.Host.Should().Be("192.168.1.20:8000");
        egress.IsEncrypted.Should().BeFalse();
        egress.Warning.Should().NotBeNullOrEmpty();
    }
}
