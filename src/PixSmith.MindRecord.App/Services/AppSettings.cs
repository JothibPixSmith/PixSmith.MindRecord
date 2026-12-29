namespace PixSmith.MindRecord.App.Services;

/// <summary>
/// The user's settings. Everything but the API keys is in Preferences (included in Android
/// backups). The keys are only in SecureStorage, which the backup rules exclude.
/// </summary>
public sealed class AppSettings
{
    public const string DefaultInstructions =
        "You turn a voice recording's transcript into a short Markdown note.\n" +
        "Start with a one-paragraph summary, then list key points, decisions and action items as bullet points.\n" +
        "Use only what is in the transcript. Write in the transcript's language.";

    private const string TranscriptionKeyName = "mindrecord.transcription.apikey";
    private const string SummaryKeyName = "mindrecord.summary.apikey";

    public string TranscriptionUrl
    {
        get => Preferences.Default.Get("transcription.url", "https://api.openai.com/v1");
        set => Preferences.Default.Set("transcription.url", value.Trim());
    }

    public string TranscriptionModel
    {
        get => Preferences.Default.Get("transcription.model", "whisper-1");
        set => Preferences.Default.Set("transcription.model", value.Trim());
    }

    /// <summary>Optional ISO-639-1 code; blank lets the server detect the language.</summary>
    public string TranscriptionLanguage
    {
        get => Preferences.Default.Get("transcription.language", string.Empty);
        set => Preferences.Default.Set("transcription.language", value.Trim());
    }

    /// <summary>Upload limit in MB, checked before uploading; 0 means none.</summary>
    public int TranscriptionMaxMegabytes
    {
        get => Preferences.Default.Get("transcription.max_mb", 25);
        set => Preferences.Default.Set("transcription.max_mb", value);
    }

    public string SummaryUrl
    {
        get => Preferences.Default.Get("summary.url", "https://api.openai.com/v1");
        set => Preferences.Default.Set("summary.url", value.Trim());
    }

    public string SummaryModel
    {
        get => Preferences.Default.Get("summary.model", string.Empty);
        set => Preferences.Default.Set("summary.model", value.Trim());
    }

    public Guid PromptId
    {
        get
        {
            var stored = Preferences.Default.Get("prompt.id", string.Empty);
            if (Guid.TryParse(stored, out var id))
            {
                return id;
            }

            id = Guid.NewGuid();
            Preferences.Default.Set("prompt.id", id.ToString());
            return id;
        }
    }

    public string PromptName
    {
        get => Preferences.Default.Get("prompt.name", "Summary");
        set => Preferences.Default.Set("prompt.name", value.Trim());
    }

    public string PromptInstructions
    {
        get => Preferences.Default.Get("prompt.instructions", DefaultInstructions);
        set => Preferences.Default.Set("prompt.instructions", value.Trim());
    }

    public bool PromptIncludesTranscript
    {
        get => Preferences.Default.Get("prompt.include_transcript", true);
        set => Preferences.Default.Set("prompt.include_transcript", value);
    }

    /// <summary>The tree URI of the notes folder, with a persisted permission.</summary>
    public string? FolderUri
    {
        get => NullIfEmpty(Preferences.Default.Get("folder.uri", string.Empty));
        set => Preferences.Default.Set("folder.uri", value ?? string.Empty);
    }

    public string? FolderName
    {
        get => NullIfEmpty(Preferences.Default.Get("folder.name", string.Empty));
        set => Preferences.Default.Set("folder.name", value ?? string.Empty);
    }

    public async Task<string?> GetTranscriptionKeyAsync()
    {
        return await SecureStorage.Default.GetAsync(TranscriptionKeyName);
    }

    public async Task<string?> GetSummaryKeyAsync()
    {
        return await SecureStorage.Default.GetAsync(SummaryKeyName);
    }

    public async Task SetTranscriptionKeyAsync(string key)
    {
        await SecureStorage.Default.SetAsync(TranscriptionKeyName, key.Trim());
    }

    public async Task SetSummaryKeyAsync(string key)
    {
        await SecureStorage.Default.SetAsync(SummaryKeyName, key.Trim());
    }

    public void ForgetKeys()
    {
        SecureStorage.Default.Remove(TranscriptionKeyName);
        SecureStorage.Default.Remove(SummaryKeyName);
    }

    private static string? NullIfEmpty(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
