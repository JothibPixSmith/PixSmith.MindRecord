using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Processing;

/// <summary>
/// Per-recording processing state. The SQLite implementation is in PixSmith.MindRecord.Storage.
/// </summary>
public interface IProcessingStore
{
    Task<ProcessingRecord?> FindAsync(string fingerprint, CancellationToken cancellationToken = default);

    /// <summary>Most recently updated first.</summary>
    Task<IReadOnlyList<ProcessingRecord>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Failed recordings whose automatic retry is due and that nobody is working on.</summary>
    Task<IReadOnlyList<ProcessingRecord>> ListDueForRetryAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds the recording if it is new, then takes the lease on it, atomically. Returns the record
    /// if the lease was taken, or null if another run holds an unexpired lease.
    /// </summary>
    Task<ProcessingRecord?> TryClaimAsync(NewRecording recording, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken = default);

    Task SaveTranscriptAsync(string fingerprint, string transcript, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task SaveSummaryAsync(string fingerprint, string summary, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Marks it done, clears the stored transcript, summary and error, and releases the lease.</summary>
    Task MarkCompletedAsync(string fingerprint, string outputLocation, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Records the failure and releases the lease. A null <paramref name="nextAttemptAt"/> means no automatic retry.</summary>
    Task MarkFailedAsync(string fingerprint, Error error, int attemptCount, DateTimeOffset? nextAttemptAt, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases every lease. Call it only when no run can be active, e.g. as the app starts, so
    /// work interrupted by the app being killed doesn't wait for its lease to expire.
    /// </summary>
    Task ReleaseAllLeasesAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Releases the lease without changing anything else (skipped or cancelled).</summary>
    Task ReleaseAsync(string fingerprint, DateTimeOffset now, CancellationToken cancellationToken = default);
}
