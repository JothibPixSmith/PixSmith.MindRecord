using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Summarization;

namespace PixSmith.MindRecord.UnitTests.Core.Summarization;

public class PromptTemplateTests
{
    [Theory]
    [InlineData(null, "do it")]
    [InlineData(" ", "do it")]
    [InlineData("Minutes", null)]
    [InlineData("Minutes", "  ")]
    public void Create_MissingNameOrInstructions_Fails(string? name, string? instructions)
    {
        var result = PromptTemplate.Create(Guid.NewGuid(), name, instructions);

        result.Error!.Code.Should().Be(ErrorCodes.InvalidPrompt);
    }

    [Fact]
    public void Render_ReplacesPlaceholders()
    {
        var prompt = PromptTemplate.Create(Guid.NewGuid(), "Minutes", "Write minutes for {{TITLE}}, held {{date}}.").Value;
        var recording = new RecordingInfo("id", "Team sync.mp3");

        var rendered = prompt.Render(recording, new DateTimeOffset(2026, 12, 28, 9, 15, 0, TimeSpan.FromHours(1)));

        rendered.Should().Be("Write minutes for Team sync, held 2026-12-28.");
    }

    [Fact]
    public void Render_NoPlaceholders_ReturnsInstructions()
    {
        var prompt = PromptTemplate.Create(Guid.NewGuid(), " Minutes ", " Summarise. ").Value;

        prompt.Name.Should().Be("Minutes");
        prompt.Render(new RecordingInfo("id", "x.mp3"), DateTimeOffset.UnixEpoch).Should().Be("Summarise.");
    }
}
