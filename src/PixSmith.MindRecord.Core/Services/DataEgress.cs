namespace PixSmith.MindRecord.Core.Services;

/// <summary>
/// Describes a step that sends the user's data off the phone, so the app can label it before
/// and while it happens. Steps that keep data on the device report no egress (null).
/// </summary>
/// <param name="Data">What leaves the phone, e.g. "the audio recording".</param>
/// <param name="Purpose">Why, e.g. "transcription".</param>
/// <param name="Endpoint">Where it goes.</param>
/// <param name="Warning">Set when the connection is not encrypted.</param>
public sealed record DataEgress(string Data, string Purpose, Uri Endpoint, bool IsEncrypted, string? Warning)
{
    public string Host => Endpoint.IsDefaultPort ? Endpoint.Host : $"{Endpoint.Host}:{Endpoint.Port}";

    /// <summary>A one-line label for the UI, e.g. "Sends the audio recording to api.openai.com for transcription."</summary>
    public string Label => $"Sends {Data} to {Host} for {Purpose}.";

    internal static DataEgress For(ServiceEndpoint endpoint, string data, string purpose)
    {
        return new DataEgress(data, purpose, endpoint.BaseUri, endpoint.IsEncrypted, endpoint.SecurityWarning);
    }
}
