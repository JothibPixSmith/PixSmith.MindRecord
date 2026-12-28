using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.UnitTests.Core.Results;

public class ResultTests
{
    [Fact]
    public void Success_HasValueAndNoError()
    {
        Result<int> result = 42;

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(42);
        result.Error.Should().BeNull();
    }

    [Fact]
    public void Failure_ReadingValue_Throws()
    {
        Result<int> result = Error.Permanent("x", "broken");

        var read = () => result.Value;

        result.IsFailure.Should().BeTrue();
        read.Should().Throw<InvalidOperationException>().WithMessage("*x*");
    }
}
