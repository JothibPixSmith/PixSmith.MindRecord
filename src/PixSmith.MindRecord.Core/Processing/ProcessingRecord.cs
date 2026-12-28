using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Processing;

/// <summary>
/// What is known about one recording, keyed by its content fingerprint. The transcript and
/// summary are kept only until the note is written, so a retry doesn't upload or pay twice.
/// </summary>
/// <param name="SourceId">The source ID it was last seen under.</param>
/// <param name="NextAttemptAt">When an automatic retry is due; null if none will happen.</param>
/// <param name="LeaseUntil">Set while a run is working on it, so two runs never overlap.</param>
public sealed record ProcessingRecord(
    string Fingerprint,
    string SourceId,
    string DisplayName,
    long SizeBytes,
    ProcessingStatus Status,
    int AttemptCount,
    DateTimeOffset? NextAttemptAt,
    Error? LastError,
    string? Transcript,
    string? Summary,
    string? OutputLocation,
    DateTimeOffset? LeaseUntil,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt)
{
    /// <summary>Failed for good: needs the user to retry it by hand.</summary>
    public bool NeedsAttention => Status == ProcessingStatus.Failed && NextAttemptAt is null;
}
