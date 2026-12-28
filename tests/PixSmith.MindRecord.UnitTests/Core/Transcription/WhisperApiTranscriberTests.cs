using System.Net;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;
using PixSmith.MindRecord.Core.Transcription;
using PixSmith.MindRecord.UnitTests.TestSupport;

namespace PixSmith.MindRecord.UnitTests.Core.Transcription;

public class WhisperApiTranscriberTests
{
    private static AiServiceSettings Settings(string url = "https://api.openai.com/v1", string? key = "sk-test")
    {
        return new AiServiceSettings(ServiceEndpoint.Create(url).Value, "whisper-1", ApiKey.FromString(key));
    }

    private static AudioUpload Audio()
    {
        var bytes = TestAudio.Mp3();
        return new AudioUpload(new MemoryStream(bytes), bytes.Length);
    }

    [Fact]
    public async Task TranscribeAsync_Success_ReturnsText()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, """{"text":"  Hello there.  ","language":"en"}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings(), language: "en");

        var result = await transcriber.TranscribeAsync(Audio());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new Transcript("Hello there.", "en"));
    }

    [Fact]
    public async Task TranscribeAsync_SendsMultipartToTranscriptionsEndpoint()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, """{"text":"hi"}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings(), language: "de");

        await transcriber.TranscribeAsync(Audio());

        handler.Request!.Method.Should().Be(HttpMethod.Post);
        handler.Request.RequestUri!.ToString().Should().Be("https://api.openai.com/v1/audio/transcriptions");
        handler.Request.Headers.Authorization!.ToString().Should().Be("Bearer sk-test");
        handler.Request.Content!.Headers.ContentType!.MediaType.Should().Be("multipart/form-data");
        handler.RequestBody.Should().Contain("name=model").And.Contain("whisper-1");
        handler.RequestBody.Should().Contain("name=language").And.Contain("de");
        handler.RequestBody.Should().Contain("name=response_format").And.Contain("json");
        handler.RequestBody.Should().Contain("filename=audio.mp3").And.Contain("audio/mpeg");
    }

    [Fact]
    public async Task TranscribeAsync_DoesNotSendRealFileName()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, """{"text":"hi"}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());

        await transcriber.TranscribeAsync(Audio());

        handler.RequestBody.Should().NotContain("Call with lawyer");
        handler.RequestBody.Should().Contain($"filename={WhisperApiTranscriber.UploadFileName}");
    }

    [Fact]
    public async Task TranscribeAsync_NoKey_SendsNoAuthorizationHeader()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, """{"text":"hi"}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings("http://192.168.1.20:8000/v1", key: null));

        var result = await transcriber.TranscribeAsync(Audio());

        result.IsSuccess.Should().BeTrue();
        handler.Request!.Headers.Authorization.Should().BeNull();
        handler.RequestBody.Should().NotContain("name=language");
    }

    [Fact]
    public async Task TranscribeAsync_OverUploadLimit_FailsWithoutSending()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, """{"text":"hi"}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings(), maxUploadBytes: 25 * 1024 * 1024);

        var result = await transcriber.TranscribeAsync(new AudioUpload(new MemoryStream(), 30L * 1024 * 1024));

        result.Error!.Code.Should().Be(ErrorCodes.TooLarge);
        result.Error.Message.Should().Contain("30 MB").And.Contain("25 MB");
        handler.Calls.Should().Be(0);
    }

    [Fact]
    public async Task TranscribeAsync_Unauthorized_IsPermanentAndHidesKey()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.Unauthorized, """{"error":{"message":"Incorrect API key provided."}}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());

        var result = await transcriber.TranscribeAsync(Audio());

        result.Error!.Code.Should().Be(ErrorCodes.Unauthorized);
        result.Error.IsTransient.Should().BeFalse();
        result.Error.Message.Should().Contain("Incorrect API key provided.").And.NotContain("sk-test");
    }

    [Fact]
    public async Task TranscribeAsync_NetworkFailure_IsTransient()
    {
        var handler = StubHttpHandler.Throws(new HttpRequestException("Connection refused"));
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());

        var result = await transcriber.TranscribeAsync(Audio());

        result.Error!.Code.Should().Be(ErrorCodes.Network);
        result.Error.IsTransient.Should().BeTrue();
        result.Error.Message.Should().Contain("api.openai.com").And.Contain("Connection refused");
    }

    [Fact]
    public async Task TranscribeAsync_Timeout_IsTransient()
    {
        var handler = StubHttpHandler.Throws(new TaskCanceledException("timed out"));
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());

        var result = await transcriber.TranscribeAsync(Audio());

        result.Error!.Code.Should().Be(ErrorCodes.Timeout);
        result.Error.IsTransient.Should().BeTrue();
    }

    [Fact]
    public async Task TranscribeAsync_CallerCancels_Throws()
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, """{"text":"hi"}""");
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var act = async () => await transcriber.TranscribeAsync(Audio(), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("""{"result":"hi"}""", ErrorCodes.InvalidResponse)]
    [InlineData("""{"text":"   "}""", ErrorCodes.EmptyTranscript)]
    public async Task TranscribeAsync_UnusableResponse_FailsPermanently(string json, string code)
    {
        var handler = StubHttpHandler.Json(HttpStatusCode.OK, json);
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());

        var result = await transcriber.TranscribeAsync(Audio());

        result.Error!.Code.Should().Be(code);
        result.Error.IsTransient.Should().BeFalse();
    }

    [Fact]
    public async Task TranscribeAsync_HtmlResponse_IsTransientInvalidResponse()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Log in to Wi-Fi</html>") });
        var transcriber = new WhisperApiTranscriber(new HttpClient(handler), Settings());

        var result = await transcriber.TranscribeAsync(Audio());

        result.Error!.Code.Should().Be(ErrorCodes.InvalidResponse);
        result.Error.IsTransient.Should().BeTrue();
    }

    [Fact]
    public void Egress_DescribesAudioUpload()
    {
        var transcriber = new WhisperApiTranscriber(new HttpClient(), Settings("http://nas:8000/v1"));

        transcriber.Egress.Label.Should().Be("Sends the audio recording to nas:8000 for transcription.");
        transcriber.Egress.Warning.Should().NotBeNull();
    }
}
