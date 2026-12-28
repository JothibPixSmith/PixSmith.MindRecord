using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Services;

/// <summary>
/// Sends a request to an OpenAI-compatible API and turns every expected failure into an
/// <see cref="Error"/> that says whether a retry could help.
/// </summary>
internal static class OpenAiHttp
{
    private const int MaxErrorDetailLength = 300;

    public static void Authorize(HttpRequestMessage request, ApiKey? apiKey)
    {
        if (apiKey is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Reveal());
        }
    }

    public static async Task<Result<T>> SendAsync<T>(
        HttpClient httpClient,
        HttpRequestMessage request,
        Func<JsonElement, Result<T>> parse,
        CancellationToken cancellationToken)
    {
        var host = request.RequestUri?.Authority ?? "the server";
        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                return MapFailure(response.StatusCode, body, host);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return parse(document.RootElement);
        }
        catch (HttpRequestException exception)
        {
            return Error.Transient(ErrorCodes.Network, $"Could not reach {host}: {exception.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error.Transient(ErrorCodes.Timeout, $"{host} took too long to answer.");
        }
        catch (JsonException)
        {
            // Often a captive portal or proxy answering with HTML, so worth another try later.
            return Error.Transient(ErrorCodes.InvalidResponse, $"{host} answered with something that isn't JSON. Check the address.");
        }
    }

    internal static Error MapFailure(HttpStatusCode status, string body, string host)
    {
        var (detail, code) = ReadErrorBody(body);
        var suffix = string.IsNullOrEmpty(detail) ? string.Empty : $" {host} said: {detail}";
        var number = (int)status;

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return Error.Permanent(ErrorCodes.Unauthorized, $"{host} rejected the API key ({number}).{suffix}");
        }

        if (status == HttpStatusCode.NotFound)
        {
            return Error.Permanent(ErrorCodes.NotFound, $"{host} has no such endpoint or model ({number}). Check the address and the model name.{suffix}");
        }

        if (status == HttpStatusCode.RequestEntityTooLarge)
        {
            return Error.Permanent(ErrorCodes.TooLarge, $"{host} says the recording is too large ({number}).{suffix}");
        }

        if (status == HttpStatusCode.TooManyRequests)
        {
            if (code == "insufficient_quota")
            {
                return Error.Permanent(ErrorCodes.QuotaExceeded, $"The account on {host} has run out of credit.{suffix}");
            }

            return Error.Transient(ErrorCodes.RateLimited, $"{host} is limiting requests ({number}).{suffix}");
        }

        if (status is HttpStatusCode.RequestTimeout || number == 425 || number >= 500)
        {
            return Error.Transient(ErrorCodes.ServerError, $"{host} had a problem ({number}).{suffix}");
        }

        return Error.Permanent(ErrorCodes.Rejected, $"{host} refused the request ({number}).{suffix}");
    }

    private static (string? Detail, string? Code) ReadErrorBody(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, null);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.String)
                {
                    return (Truncate(error.GetString()), null);
                }

                if (error.ValueKind == JsonValueKind.Object)
                {
                    var message = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
                    var code = error.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                    return (Truncate(message), code);
                }
            }

            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("detail", out var detail)
                && detail.ValueKind == JsonValueKind.String)
            {
                return (Truncate(detail.GetString()), null);
            }
        }
        catch (JsonException)
        {
            // Not JSON: fall through and show the start of the body.
        }

        return (Truncate(body), null);
    }

    private static string? Truncate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = text.Trim().ReplaceLineEndings(" ");
        return text.Length <= MaxErrorDetailLength ? text : text[..MaxErrorDetailLength] + "…";
    }
}
