using System.Net.Http.Headers;
using System.Text.Json;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.Core.Transcription;

/// <summary>
/// Calls POST {base}/audio/transcriptions on any Whisper-compatible API (OpenAI, Groq,
/// faster-whisper-server, LocalAI, whisper.cpp server, ...).
/// </summary>
public sealed class WhisperApiTranscriber : ITranscriber
{
    /// <summary>Sent instead of the real file name, which can itself be private ("Call with lawyer.mp3").</summary>
    internal const string UploadFileName = "audio.mp3";

    private readonly HttpClient _httpClient;
    private readonly AiServiceSettings _settings;

    /// <param name="language">Optional ISO-639-1 code such as "en"; null lets the server detect it.</param>
    /// <param name="maxUploadBytes">Optional limit checked before uploading (OpenAI's is 25 MB).</param>
    public WhisperApiTranscriber(HttpClient httpClient, AiServiceSettings settings, string? language = null, long? maxUploadBytes = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(settings);

        _httpClient = httpClient;
        _settings = settings;
        Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
        MaxUploadBytes = maxUploadBytes;
        Egress = DataEgress.For(settings.Endpoint, "the audio recording", "transcription");
    }

    public string? Language { get; }

    public long? MaxUploadBytes { get; }

    public DataEgress Egress { get; }

    DataEgress? ITranscriber.Egress => Egress;

    public async Task<Result<Transcript>> TranscribeAsync(AudioUpload audio, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(audio);

        if (MaxUploadBytes is { } max && audio.SizeBytes > max)
        {
            return Error.Permanent(
                ErrorCodes.TooLarge,
                $"The recording is {FormatMegabytes(audio.SizeBytes)}; {Egress.Host} accepts at most {FormatMegabytes(max)}.");
        }

        using var form = new MultipartFormDataContent();
        var file = new StreamContent(audio.Content);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");
        form.Add(file, "file", UploadFileName);
        form.Add(new StringContent(_settings.Model), "model");
        form.Add(new StringContent("json"), "response_format");
        if (Language is not null)
        {
            form.Add(new StringContent(Language), "language");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, _settings.Endpoint.Resolve("audio/transcriptions"))
        {
            Content = form,
        };
        OpenAiHttp.Authorize(request, _settings.ApiKey);

        return await OpenAiHttp.SendAsync(_httpClient, request, ParseResponse, cancellationToken);
    }

    private Result<Transcript> ParseResponse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("text", out var text)
            || text.ValueKind != JsonValueKind.String)
        {
            return Error.Permanent(ErrorCodes.InvalidResponse, $"{Egress.Host} answered without a \"text\" field. Is this a Whisper-compatible API?");
        }

        // GetString only returns null for a JSON null, and ValueKind is String here.
        var transcript = text.GetString()!.Trim();
        if (transcript.Length == 0)
        {
            return Error.Permanent(ErrorCodes.EmptyTranscript, "No speech was found in the recording.");
        }

        var language = root.TryGetProperty("language", out var lang) && lang.ValueKind == JsonValueKind.String ? lang.GetString() : null;
        return new Transcript(transcript, language);
    }

    private static string FormatMegabytes(long bytes)
    {
        return $"{bytes / 1024d / 1024d:0.#} MB";
    }
}
