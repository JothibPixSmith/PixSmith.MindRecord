using System.Net;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.UnitTests.Core.Services;

public class OpenAiHttpTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized, false)]
    [InlineData(HttpStatusCode.Forbidden, ErrorCodes.Unauthorized, false)]
    [InlineData(HttpStatusCode.NotFound, ErrorCodes.NotFound, false)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, ErrorCodes.TooLarge, false)]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.Rejected, false)]
    [InlineData(HttpStatusCode.UnprocessableEntity, ErrorCodes.Rejected, false)]
    [InlineData(HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited, true)]
    [InlineData(HttpStatusCode.RequestTimeout, ErrorCodes.ServerError, true)]
    [InlineData(HttpStatusCode.InternalServerError, ErrorCodes.ServerError, true)]
    [InlineData(HttpStatusCode.BadGateway, ErrorCodes.ServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ErrorCodes.ServerError, true)]
    public void MapFailure_StatusCode_MapsToCodeAndRetryability(HttpStatusCode status, string code, bool transient)
    {
        var error = OpenAiHttp.MapFailure(status, string.Empty, "host");

        error.Code.Should().Be(code);
        error.IsTransient.Should().Be(transient);
    }

    [Fact]
    public void MapFailure_InsufficientQuota_IsPermanent()
    {
        var body = """{"error":{"message":"You exceeded your current quota.","code":"insufficient_quota"}}""";

        var error = OpenAiHttp.MapFailure(HttpStatusCode.TooManyRequests, body, "api.openai.com");

        error.Code.Should().Be(ErrorCodes.QuotaExceeded);
        error.IsTransient.Should().BeFalse();
        error.Message.Should().Contain("You exceeded your current quota.");
    }

    [Theory]
    [InlineData("""{"error":{"message":"bad model"}}""", "bad model")]
    [InlineData("""{"error":"bad model"}""", "bad model")]
    [InlineData("""{"detail":"bad model"}""", "bad model")]
    [InlineData("bad model\nplain text", "bad model plain text")]
    public void MapFailure_IncludesServerMessage(string body, string expected)
    {
        var error = OpenAiHttp.MapFailure(HttpStatusCode.BadRequest, body, "host");

        error.Message.Should().Contain($"host said: {expected}");
    }

    [Fact]
    public void MapFailure_LongBody_IsTruncated()
    {
        var error = OpenAiHttp.MapFailure(HttpStatusCode.BadGateway, new string('x', 5000), "host");

        error.Message.Length.Should().BeLessThan(400);
    }
}
