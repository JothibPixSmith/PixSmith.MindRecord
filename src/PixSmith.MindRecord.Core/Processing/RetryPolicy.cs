using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Processing;

/// <summary>
/// Exponential back-off for transient failures. Permanent failures are never retried
/// automatically; the user retries them by hand.
/// </summary>
public sealed record RetryPolicy
{
    public static RetryPolicy Default { get; } = new();

    /// <summary>Attempts in total, counting the first.</summary>
    public int MaxAttempts { get; init; } = 5;

    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromHours(6);

    /// <summary>When to try again after <paramref name="attemptCount"/> failed attempts, or null for never.</summary>
    public DateTimeOffset? NextAttemptAt(Error error, int attemptCount, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (!error.IsTransient || attemptCount >= MaxAttempts)
        {
            return null;
        }

        var exponent = Math.Clamp(attemptCount - 1, 0, 30);
        var delay = TimeSpan.FromTicks(Math.Min(BaseDelay.Ticks * (1L << exponent), MaxDelay.Ticks));
        return now + delay;
    }
}
