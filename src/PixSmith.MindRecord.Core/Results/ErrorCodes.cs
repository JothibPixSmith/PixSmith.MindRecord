namespace PixSmith.MindRecord.Core.Results;

public static class ErrorCodes
{
    public const string InvalidEndpoint = "endpoint.invalid";
    public const string InvalidPrompt = "prompt.invalid";

    public const string SourceUnavailable = "source.unavailable";
    public const string NotMp3 = "recording.not_mp3";
    public const string TooLarge = "recording.too_large";

    public const string Network = "service.network";
    public const string Timeout = "service.timeout";
    public const string Unauthorized = "service.unauthorized";
    public const string NotFound = "service.not_found";
    public const string RateLimited = "service.rate_limited";
    public const string QuotaExceeded = "service.quota_exceeded";
    public const string ServerError = "service.server_error";
    public const string Rejected = "service.rejected";
    public const string InvalidResponse = "service.invalid_response";
    public const string EmptyTranscript = "transcription.empty";
    public const string EmptySummary = "summary.empty";

    public const string DestinationUnavailable = "destination.unavailable";

    public const string Unexpected = "unexpected";
}
