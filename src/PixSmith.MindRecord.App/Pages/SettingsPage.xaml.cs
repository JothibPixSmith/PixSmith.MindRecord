using System.Globalization;
using PixSmith.MindRecord.App.Services;
using PixSmith.MindRecord.Core.Services;
using PixSmith.MindRecord.Core.Summarization;

namespace PixSmith.MindRecord.App.Pages;

public partial class SettingsPage : ContentPage
{
    private readonly AppSettings _settings;
    private readonly IAndroidStorage _storage;
    private readonly ProcessingCoordinator _coordinator;

    public SettingsPage(AppSettings settings, IAndroidStorage storage, ProcessingCoordinator coordinator)
    {
        InitializeComponent();
        _settings = settings;
        _storage = storage;
        _coordinator = coordinator;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        TranscriptionUrl.Text = _settings.TranscriptionUrl;
        TranscriptionModel.Text = _settings.TranscriptionModel;
        TranscriptionLanguage.Text = _settings.TranscriptionLanguage;
        TranscriptionMaxMb.Text = _settings.TranscriptionMaxMegabytes.ToString(CultureInfo.InvariantCulture);
        SummaryUrl.Text = _settings.SummaryUrl;
        SummaryModel.Text = _settings.SummaryModel;
        PromptName.Text = _settings.PromptName;
        PromptInstructions.Text = _settings.PromptInstructions;
        IncludeTranscript.IsChecked = _settings.PromptIncludesTranscript;
        TranscriptionKey.Text = string.Empty;
        SummaryKey.Text = string.Empty;
        TranscriptionKey.Placeholder = KeyPlaceholder(await _settings.GetTranscriptionKeyAsync());
        SummaryKey.Placeholder = KeyPlaceholder(await _settings.GetSummaryKeyAsync());
        ShowFolder();
    }

    private static string KeyPlaceholder(string? key)
    {
        return string.IsNullOrEmpty(key) ? "No key saved" : "Key saved";
    }

    private void OnUrlChanged(object? sender, TextChangedEventArgs e)
    {
        var warning = sender == TranscriptionUrl ? TranscriptionWarning : SummaryWarning;
        var endpoint = ServiceEndpoint.Create(e.NewTextValue);
        var text = endpoint.IsSuccess ? endpoint.Value.SecurityWarning : null;
        warning.Text = text is null ? null : $"⚠ {text}";
        warning.IsVisible = text is not null;
    }

    private async void OnChooseFolderClicked(object? sender, EventArgs e)
    {
        try
        {
            var choice = await _storage.PickFolderAsync();
            if (choice is null)
            {
                return;
            }

            if (_settings.FolderUri is { } old && old != choice.Uri)
            {
                _storage.ReleaseFolder(old);
            }

            _settings.FolderUri = choice.Uri;
            _settings.FolderName = choice.Name;
            ShowFolder();
            await _coordinator.ProcessPendingAsync();
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync("Couldn't use that folder", exception.Message, "OK");
        }
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        var problems = new List<string>();
        var stt = ServiceEndpoint.Create(TranscriptionUrl.Text);
        var llm = ServiceEndpoint.Create(SummaryUrl.Text);
        if (stt.IsFailure)
        {
            problems.Add($"Transcription: {stt.Error.Message}");
        }

        if (llm.IsFailure)
        {
            problems.Add($"Summary: {llm.Error.Message}");
        }

        if (string.IsNullOrWhiteSpace(TranscriptionModel.Text) || string.IsNullOrWhiteSpace(SummaryModel.Text))
        {
            problems.Add("Enter both model names.");
        }

        var prompt = PromptTemplate.Create(_settings.PromptId, PromptName.Text, PromptInstructions.Text, IncludeTranscript.IsChecked);
        if (prompt.IsFailure)
        {
            problems.Add($"Prompt: {prompt.Error.Message}");
        }

        if (!int.TryParse(TranscriptionMaxMb.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var maxMb))
        {
            problems.Add("The upload limit must be a whole number of MB (0 for none).");
        }

        if (problems.Count > 0)
        {
            await DisplayAlertAsync("Check these settings", string.Join("\n\n", problems), "OK");
            return;
        }

        var warnings = new[] { ("Transcription", stt.Value), ("Summary", llm.Value) }
            .Where(s => s.Item2.SecurityWarning is not null)
            .Select(s => $"{s.Item1} ({s.Item2.BaseUri.Authority}): {s.Item2.SecurityWarning}")
            .ToList();
        if (warnings.Count > 0
            && !await DisplayAlertAsync("Unencrypted connection", string.Join("\n\n", warnings), "Use it anyway", "Cancel"))
        {
            return;
        }

        _settings.TranscriptionUrl = TranscriptionUrl.Text;
        _settings.TranscriptionModel = TranscriptionModel.Text;
        _settings.TranscriptionLanguage = TranscriptionLanguage.Text ?? string.Empty;
        _settings.TranscriptionMaxMegabytes = maxMb;
        _settings.SummaryUrl = SummaryUrl.Text;
        _settings.SummaryModel = SummaryModel.Text;
        _settings.PromptName = PromptName.Text;
        _settings.PromptInstructions = PromptInstructions.Text;
        _settings.PromptIncludesTranscript = IncludeTranscript.IsChecked;

        if (!string.IsNullOrWhiteSpace(TranscriptionKey.Text))
        {
            await _settings.SetTranscriptionKeyAsync(TranscriptionKey.Text);
        }

        if (!string.IsNullOrWhiteSpace(SummaryKey.Text))
        {
            await _settings.SetSummaryKeyAsync(SummaryKey.Text);
        }

        TranscriptionKey.Text = string.Empty;
        SummaryKey.Text = string.Empty;
        TranscriptionKey.Placeholder = KeyPlaceholder(await _settings.GetTranscriptionKeyAsync());
        SummaryKey.Placeholder = KeyPlaceholder(await _settings.GetSummaryKeyAsync());

        await DisplayAlertAsync("Saved", "Settings saved.", "OK");
        await _coordinator.ProcessPendingAsync();
    }

    private async void OnForgetKeysClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync("Forget API keys?", "Both saved keys are deleted from this phone.", "Forget", "Cancel"))
        {
            _settings.ForgetKeys();
            TranscriptionKey.Placeholder = "No key saved";
            SummaryKey.Placeholder = "No key saved";
        }
    }

    private void ShowFolder()
    {
        var uri = _settings.FolderUri;
        if (uri is null)
        {
            FolderLabel.Text = "No folder chosen yet. Pick your Obsidian vault or any folder.";
        }
        else if (!_storage.HasFolderAccess(uri))
        {
            FolderLabel.Text = $"MindRecord lost access to \"{_settings.FolderName}\". Choose it again.";
        }
        else
        {
            FolderLabel.Text = $"Notes go to \"{_settings.FolderName}\".";
        }
    }
}
