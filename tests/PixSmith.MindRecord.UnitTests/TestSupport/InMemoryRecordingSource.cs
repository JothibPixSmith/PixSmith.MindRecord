using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.UnitTests.TestSupport;

internal sealed class InMemoryRecordingSource : IRecordingSource
{
    private readonly Dictionary<string, byte[]> _files = new();

    public int Opens { get; private set; }

    public Error? OpenFailure { get; set; }

    /// <summary>Fail only from this open onwards (1-based), e.g. 2 to fail the upload but not the fingerprint.</summary>
    public int FailFromOpen { get; set; } = 1;

    public RecordingInfo Add(string displayName, byte[] content, DateTimeOffset? lastModified = null)
    {
        var id = $"content://test/{Guid.NewGuid():N}";
        _files[id] = content;
        return new RecordingInfo(id, displayName, content.Length, lastModified);
    }

    public Task<IReadOnlyList<RecordingInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Result<Stream> OpenRead(RecordingInfo recording)
    {
        Opens++;
        if (OpenFailure is not null && Opens >= FailFromOpen)
        {
            return Result.Failure<Stream>(OpenFailure);
        }

        return Result.Success<Stream>(new MemoryStream(_files[recording.SourceId], writable: false));
    }

    public Task<Result<Stream>> OpenReadAsync(RecordingInfo recording, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(OpenRead(recording));
    }
}
