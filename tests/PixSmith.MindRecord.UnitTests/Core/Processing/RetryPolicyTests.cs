using PixSmith.MindRecord.Core.Processing;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.UnitTests.Core.Processing;

public class RetryPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Error Transient = Error.Transient("t", "busy");

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    public void NextAttemptAt_Transient_DoublesDelay(int attempts, int minutes)
    {
        var policy = new RetryPolicy { MaxAttempts = 10, BaseDelay = TimeSpan.FromMinutes(1) };

        policy.NextAttemptAt(Transient, attempts, Now).Should().Be(Now.AddMinutes(minutes));
    }

    [Fact]
    public void NextAttemptAt_CapsAtMaxDelay()
    {
        var policy = new RetryPolicy { MaxAttempts = 100, BaseDelay = TimeSpan.FromMinutes(1), MaxDelay = TimeSpan.FromHours(6) };

        policy.NextAttemptAt(Transient, 60, Now).Should().Be(Now.AddHours(6));
    }

    [Fact]
    public void NextAttemptAt_AttemptsUsedUp_ReturnsNull()
    {
        var policy = new RetryPolicy { MaxAttempts = 3 };

        policy.NextAttemptAt(Transient, 2, Now).Should().NotBeNull();
        policy.NextAttemptAt(Transient, 3, Now).Should().BeNull();
    }

    [Fact]
    public void NextAttemptAt_Permanent_ReturnsNull()
    {
        RetryPolicy.Default.NextAttemptAt(Error.Permanent("p", "bad key"), 1, Now).Should().BeNull();
    }
}
