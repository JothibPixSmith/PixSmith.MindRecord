namespace PixSmith.MindRecord.Core.Services;

/// <summary>
/// Connection settings for one OpenAI-compatible service. The API key is passed in from
/// SecureStorage at the moment of use and is never persisted with the rest of the settings.
/// </summary>
public sealed class AiServiceSettings
{
    public AiServiceSettings(ServiceEndpoint endpoint, string model, ApiKey? apiKey = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        Endpoint = endpoint;
        Model = model.Trim();
        ApiKey = apiKey;
    }

    public ServiceEndpoint Endpoint { get; }

    public string Model { get; }

    public ApiKey? ApiKey { get; }
}
