namespace PixSmith.MindRecord.UnitTests.TestSupport;

internal static class TestAudio
{
    /// <summary>Starts with an ID3 tag, so it passes the MP3 check; the rest makes it unique.</summary>
    public static byte[] Mp3(string marker = "a")
    {
        return [.. "ID3"u8.ToArray(), 0x04, 0x00, .. System.Text.Encoding.UTF8.GetBytes(marker)];
    }

    public static byte[] NotMp3()
    {
        return "RIFF....WAVE"u8.ToArray();
    }
}
