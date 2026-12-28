using System.Security.Cryptography;

namespace PixSmith.MindRecord.Core.Recordings;

/// <summary>
/// Identifies a recording by its content, so the same audio is never processed twice even when
/// it arrives again under another name or URI (a second share, a copy in another folder).
/// </summary>
public sealed record RecordingFingerprint(string Sha256, long SizeBytes, bool LooksLikeMp3)
{
    private const int HeaderLength = 4;

    public static async Task<RecordingFingerprint> ComputeAsync(Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        var header = new byte[HeaderLength];
        var headerLength = 0;
        long size = 0;

        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (headerLength < HeaderLength)
            {
                var take = Math.Min(HeaderLength - headerLength, read);
                Array.Copy(buffer, 0, header, headerLength, take);
                headerLength += take;
            }

            hash.AppendData(buffer, 0, read);
            size += read;
        }

        var sha = Convert.ToHexStringLower(hash.GetHashAndReset());
        return new RecordingFingerprint(sha, size, Mp3Format.HasMp3Header(header.AsSpan(0, headerLength)));
    }
}
