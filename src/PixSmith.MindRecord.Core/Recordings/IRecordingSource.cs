using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Recordings;

/// <summary>
/// Where recordings come from: a picked file, a shared file, later a watched folder or a
/// companion app. Implementations live in the app (Android content URIs, not System.IO paths).
/// </summary>
public interface IRecordingSource
{
    Task<IReadOnlyList<RecordingInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the recording for reading. The processor opens it more than once (to fingerprint,
    /// then to upload), so every call must return a fresh stream from the start of the file.
    /// Fails with <see cref="ErrorCodes.SourceUnavailable"/> if the file is gone or access was revoked.
    /// </summary>
    /// <remarks>
    /// Both versions exist because some sources open synchronously (app-private files) and others
    /// may not (always-await). Async code calls <see cref="OpenReadAsync"/>; a source with no async
    /// work puts its logic in <see cref="OpenRead"/> and only wraps it in <see cref="OpenReadAsync"/>.
    /// </remarks>
    Result<Stream> OpenRead(RecordingInfo recording);

    /// <inheritdoc cref="OpenRead"/>
    Task<Result<Stream>> OpenReadAsync(RecordingInfo recording, CancellationToken cancellationToken = default);
}
