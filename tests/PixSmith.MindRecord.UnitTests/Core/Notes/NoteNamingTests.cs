using PixSmith.MindRecord.Core.Notes;

namespace PixSmith.MindRecord.UnitTests.Core.Notes;

public class NoteNamingTests
{
    [Theory]
    [InlineData("Team sync 3.mp3", "Team sync 3")]
    [InlineData("a/b:c*d?e\"f<g>h|i.mp3", "a b c d e f g h i")]
    [InlineData("[draft] idea #2 ^x.mp3", "draft idea 2 x")]
    [InlineData("  spaced    out  .mp3", "spaced out")]
    [InlineData("..hidden.mp3", "hidden")]
    [InlineData("trailing dots....mp3", "trailing dots")]
    [InlineData(".mp3", "Recording")]
    [InlineData("???.mp3", "Recording")]
    [InlineData("tab\there.mp3", "tab here")]
    [InlineData("Ünïcødé 会议.mp3", "Ünïcødé 会议")]
    public void TitleFrom_MakesSafeTitle(string displayName, string expected)
    {
        NoteNaming.TitleFrom(displayName).Should().Be(expected);
    }

    [Fact]
    public void TitleFrom_VeryLongName_IsShortened()
    {
        NoteNaming.TitleFrom(new string('a', 300) + ".mp3").Should().HaveLength(100);
    }

    [Fact]
    public void TitleFrom_DoesNotSplitSurrogatePair()
    {
        var title = NoteNaming.TitleFrom(new string('a', 99) + "😀😀.mp3");

        title.Should().Be(new string('a', 99));
    }

    [Fact]
    public void FileNameFor_PrefixesDateInRecordingsOwnOffset()
    {
        var recordedAt = new DateTimeOffset(2026, 12, 28, 9, 5, 0, TimeSpan.FromHours(-5));

        NoteNaming.FileNameFor("Team sync", recordedAt).Should().Be("2026-12-28 0905 Team sync.md");
    }
}
