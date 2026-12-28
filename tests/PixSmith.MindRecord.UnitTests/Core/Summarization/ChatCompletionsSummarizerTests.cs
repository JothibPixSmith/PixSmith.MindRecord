using System.Net;
using System.Text.Json;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;
using PixSmith.MindRecord.Core.Summarization;
using PixSmith.MindRecord.UnitTests.TestSupport;

namespace PixSmith.MindRecord.UnitTests.Core.Summarization;

public class ChatCompletionsSummarizerTests
{
    private static AiServiceSettings Settings(string? key = "sk-test")
    {
        return new AiServiceSettings(ServiceEndpoint.Create("https://llm.example.com/v1").Value, "gpt-test", ApiKey.FromString(key));
    }

    private static string Reply(string content)
    {
        return JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } } });
    }

    [Fact]
    public async Task SummarizeAsync_SendsPromptAsSystemAndTranscriptAsUser()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, Reply("# Summary"));
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(handler), Settings());

        await summarizer.SummarizeAsync(new SummaryRequest("Summarise \"this\".", "We met on Monday."));

        handler.Request!.RequestUri!.ToString().Should().Be("https://llm.example.com/v1/chat/completions");
        handler.Request.Headers.Authorization!.ToString().Should().Be("Bearer sk-test");
        using var body = JsonDocument.Parse(handler.RequestBody!);
        body.RootElement.GetProperty("model").GetString().Should().Be("gpt-test");
        var messages = body.RootElement.GetProperty("messages");
        messages.GetArrayLength().Should().Be(2);
        messages[0].GetProperty("role").GetString().Should().Be("system");
        messages[0].GetProperty("content").GetString().Should().Be("Summarise \"this\".");
        messages[1].GetProperty("role").GetString().Should().Be("user");
        messages[1].GetProperty("content").GetString().Should().Be("We met on Monday.");
    }

    [Fact]
    public async Task SummarizeAsync_Success_ReturnsTrimmedContent()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, Reply("\n\n# Summary\n- point\n"));
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(handler), Settings());

        var result = await summarizer.SummarizeAsync(new SummaryRequest("p", "t"));

        result.Value.Should().Be("# Summary\n- point");
    }

    [Fact]
    public async Task SummarizeAsync_LeadingThinkBlock_IsRemoved()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, Reply("<think>\nLet me see...\n</think>\n\n# Summary"));
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(handler), Settings());

        var result = await summarizer.SummarizeAsync(new SummaryRequest("p", "t"));

        result.Value.Should().Be("# Summary");
    }

    [Fact]
    public async Task SummarizeAsync_NoKey_SendsNoAuthorizationHeader()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, Reply("ok"));
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(handler), Settings(key: null));

        await summarizer.SummarizeAsync(new SummaryRequest("p", "t"));

        handler.Request!.Headers.Authorization.Should().BeNull();
    }

    [Theory]
    [InlineData("""{"choices":[]}""", ErrorCodes.InvalidResponse)]
    [InlineData("""{"choices":[{"message":{"content":null}}]}""", ErrorCodes.InvalidResponse)]
    [InlineData("""{"choices":[{"message":{"content":"  "}}]}""", ErrorCodes.EmptySummary)]
    [InlineData("""{"choices":[{"message":{"content":"<think>only thinking</think>"}}]}""", ErrorCodes.EmptySummary)]
    public async Task SummarizeAsync_UnusableResponse_FailsPermanently(string json, string code)
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, json);
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(handler), Settings());

        var result = await summarizer.SummarizeAsync(new SummaryRequest("p", "t"));

        result.Error!.Code.Should().Be(code);
        result.Error.IsTransient.Should().BeFalse();
    }

    [Fact]
    public async Task SummarizeAsync_ServerError_IsTransient()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.ServiceUnavailable, """{"error":{"message":"overloaded"}}""");
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(handler), Settings());

        var result = await summarizer.SummarizeAsync(new SummaryRequest("p", "t"));

        result.Error!.Code.Should().Be(ErrorCodes.ServerError);
        result.Error.IsTransient.Should().BeTrue();
        result.Error.Message.Should().Contain("overloaded");
    }

    [Fact]
    public void Egress_DescribesTranscriptUpload()
    {
        var summarizer = new ChatCompletionsSummarizer(new HttpClient(), Settings());

        summarizer.Egress.Label.Should().Be("Sends the transcript and your prompt to llm.example.com for summarising.");
        summarizer.Egress.IsEncrypted.Should().BeTrue();
    }
}
