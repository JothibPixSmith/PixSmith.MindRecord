namespace PixSmith.MindRecord.Core.Processing;

public enum SkipReason
{
    AlreadyCompleted,
    InProgressElsewhere,
    WaitingForRetry,
    FailedPermanently,
}

/// <param name="SkipReason">Set when nothing was done.</param>
public sealed record ProcessingOutcome(ProcessingRecord? Record, SkipReason? SkipReason)
{
    public bool WasSkipped => SkipReason is not null;
}
