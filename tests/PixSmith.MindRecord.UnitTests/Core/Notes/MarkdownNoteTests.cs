using PixSmith.MindRecord.Core.Notes;

namespace PixSmith.MindRecord.UnitTests.Core.Notes;

public class MarkdownNoteTests
{
    private static readonly DateTimeOffset Recorded = new(2026, 12, 28, 9, 15, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset Processed = new(2026, 12, 28, 10, 0, 30, TimeSpan.Zero);

    [Fact]
    public void Create_WritesFrontMatterSummaryAndTranscript()
    {
        var note = MarkdownNote.Create(new NoteContent("Team sync", Recorded, Processed, "Team sync.mp3", "Minutes", "# Minutes\r\n- one\r\n", "We met."));

        note.FileName.Should().Be("2026-12-28 0915 Team sync.md");
        note.Content.Should().Be(
            "---\n" +
            "title: \"Team sync\"\n" +
            "recorded: 2026-12-28T09:15:00+01:00\n" +
            "processed: 2026-12-28T10:00:30+00:00\n" +
            "source: \"Team sync.mp3\"\n" +
            "prompt: \"Minutes\"\n" +
            "tags: [mindrecord]\n" +
            "---\n" +
            "\n" +
            "# Minutes\n- one\n" +
            "\n## Transcript\n\n" +
            "We met.\n");
    }

    [Fact]
    public void Create_NoTranscript_OmitsSection()
    {
        var note = MarkdownNote.Create(new NoteContent("x", Recorded, Processed, "x.mp3", "p", "Summary", null));

        note.Content.Should().NotContain("## Transcript");
        note.Content.Should().EndWith("---\n\nSummary\n");
    }

    [Fact]
    public void Create_HostileValues_CannotBreakFrontMatter()
    {
        var note = MarkdownNote.Create(new NoteContent("x", Recorded, Processed, "evil\"\n---\ninjected: true\\.mp3", "p\u0001", "s", null));

        note.Content.Should().Contain("source: \"evil\\\" --- injected: true\\\\.mp3\"\n");
        note.Content.Should().Contain("prompt: \"p\"\n");
        note.Content.Split('\n').Count(line => line == "---").Should().Be(2);
    }
}
