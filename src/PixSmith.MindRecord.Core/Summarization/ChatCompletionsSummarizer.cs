using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.Core.Summarization;

/// <summary>
/// Calls POST {base}/chat/completions on any OpenAI-compatible API (OpenAI, OpenRouter, Ollama,
/// LM Studio, vLLM, llama.cpp server, ...).
/// </summary>
public sealed partial class ChatCompletionsSummarizer : ISummarizer
{
    private readonly HttpClient _httpClient;
    private readonly AiServiceSettings _settings;

    public ChatCompletionsSummarizer(HttpClient httpClient, AiServiceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(settings);

        _httpClient = httpClient;
        _settings = settings;
        Egress = DataEgress.For(settings.Endpoint, "the transcript and your prompt", "summarising");
    }

    public DataEgress Egress { get; }

    DataEgress? ISummarizer.Egress => Egress;

    public async Task<Result<string>> SummarizeAsync(SummaryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var body = new ChatRequest(
            _settings.Model,
            [new ChatMessage("system", request.Instructions), new ChatMessage("user", request.Transcript)]);

        using var message = new HttpRequestMessage(HttpMethod.Post, _settings.Endpoint.Resolve("chat/completions"))
        {
            Content = JsonContent.Create(body, ChatJsonContext.Default.ChatRequest),
        };
        OpenAiHttp.Authorize(message, _settings.ApiKey);

        return await OpenAiHttp.SendAsync(_httpClient, message, ParseResponse, cancellationToken);
    }

    private Result<string> ParseResponse(JsonElement root)
    {
        string? content = null;
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("choices", out var choices)
            && choices.ValueKind == JsonValueKind.Array
            && choices.GetArrayLength() > 0
            && choices[0].ValueKind == JsonValueKind.Object
            && choices[0].TryGetProperty("message", out var msg)
            && msg.ValueKind == JsonValueKind.Object
            && msg.TryGetProperty("content", out var c)
            && c.ValueKind == JsonValueKind.String)
        {
            content = c.GetString();
        }

        if (content is null)
        {
            return Error.Permanent(ErrorCodes.InvalidResponse, $"{Egress.Host} answered without choices[0].message.content. Is this an OpenAI-compatible chat API?");
        }

        // Reasoning models served locally (e.g. DeepSeek-R1 on Ollama) put their thinking first.
        content = ThinkBlock().Replace(content, string.Empty).Trim();
        if (content.Length == 0)
        {
            return Error.Permanent(ErrorCodes.EmptySummary, $"{Egress.Host} returned an empty answer.");
        }

        return content;
    }

    [GeneratedRegex(@"^\s*<think>.*?</think>", RegexOptions.Singleline)]
    private static partial Regex ThinkBlock();
}

internal sealed record ChatRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages);

internal sealed record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

/// <summary>Source-generated, so serialization survives trimming in the Android build.</summary>
[JsonSerializable(typeof(ChatRequest))]
internal sealed partial class ChatJsonContext : JsonSerializerContext;
