using PixSmith.MindRecord.Core.Recordings;

namespace PixSmith.MindRecord.UnitTests.Core.Recordings;

public class Mp3FormatTests
{
    [Theory]
    [InlineData(new byte[] { 0x49, 0x44, 0x33, 0x04 })] // "ID3"
    [InlineData(new byte[] { 0xFF, 0xFB, 0x90, 0x00 })] // MPEG-1 Layer III
    [InlineData(new byte[] { 0xFF, 0xF3, 0x90, 0x00 })] // MPEG-2 Layer III
    [InlineData(new byte[] { 0xFF, 0xE3, 0x90, 0x00 })] // MPEG-2.5 Layer III
    public void HasMp3Header_Mp3_ReturnsTrue(byte[] header)
    {
        Mp3Format.HasMp3Header(header).Should().BeTrue();
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0xFF })]
    [InlineData(new byte[] { 0xFF, 0xF1, 0x50, 0x80 })] // ADTS AAC (layer 00)
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46 })] // "RIFF" (WAV)
    [InlineData(new byte[] { 0x00, 0x00, 0x00, 0x20 })] // MP4/M4A box
    [InlineData(new byte[] { 0x4F, 0x67, 0x67, 0x53 })] // "OggS"
    [InlineData(new byte[] { 0xFF, 0xEB, 0x90, 0x00 })] // reserved MPEG version
    public void HasMp3Header_NotMp3_ReturnsFalse(byte[] header)
    {
        Mp3Format.HasMp3Header(header).Should().BeFalse();
    }
}
