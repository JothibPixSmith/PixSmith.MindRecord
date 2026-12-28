namespace PixSmith.MindRecord.Core.Recordings;

/// <summary>
/// A cheap check that a file starts like an MP3, so a wrong file fails on the phone instead of
/// being uploaded first.
/// </summary>
public static class Mp3Format
{
    public static bool HasMp3Header(ReadOnlySpan<byte> header)
    {
        // An ID3v2 tag: "ID3".
        if (header.Length >= 3 && header[0] == (byte)'I' && header[1] == (byte)'D' && header[2] == (byte)'3')
        {
            return true;
        }

        // An MPEG audio frame: 11 sync bits, then a layer that isn't 00. Layer 00 is ADTS (AAC).
        if (header.Length >= 2 && header[0] == 0xFF && (header[1] & 0xE0) == 0xE0)
        {
            var layer = (header[1] >> 1) & 0b11;
            var version = (header[1] >> 3) & 0b11;
            return layer != 0 && version != 0b01;
        }

        return false;
    }
}
