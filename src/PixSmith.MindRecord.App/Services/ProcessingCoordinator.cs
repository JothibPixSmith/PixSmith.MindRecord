using System.Globalization;
using PixSmith.MindRecord.Core.Processing;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;
using PixSmith.MindRecord.Core.Summarization;
using PixSmith.MindRecord.Core.Transcription;
using PixSmith.MindRecord.Storage;

namespace PixSmith.MindRecord.App.Services;

/// <summary>
/// Runs the inbox through <see cref="RecordingProcessor"/>, one recording at a time, while the
/// app is open: right after a pick or share, on start, and every minute for due retries.
/// </summary>
public sealed class ProcessingCoordinator
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    private readonly AppSettings _settings;
    private readonly Inbox _inbox;
    private readonly IAndroidStorage _storage;
    private readonly HttpClient _httpClient;
    private readonly TimeProvider _timeProvider;
    private readonly Lazy<Task<SqliteProcessingStore>> _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _forced = [];
    private readonly object _forcedLock = new();
    private volatile bool _runAgain;
    private int _started;

    public ProcessingCoordinator(AppSettings settings, Inbox inbox, IAndroidStorage storage, HttpClient httpClient, TimeProvider timeProvider)
    {
        _settings = settings;
        _inbox = inbox;
        _storage = storage;
        _httpClient = httpClient;
        _timeProvider = timeProvider;
        _store = new Lazy<Task<SqliteProcessingStore>>(async () =>
            await SqliteProcessingStore.OpenAsync(Path.Combine(FileSystem.AppDataDirectory, "mindrecord.db")));
    }

    /// <summary>Raised (on any thread) when the list or the current activity changes.</summary>
    public event EventHandler? Changed;

    /// <summary>What is happening now, e.g. "Transcribing Team sync.mp3", or null when idle.</summary>
    public string? Activity { get; private set; }

    /// <summary>The data label for the step running now (see <see cref="DataEgress"/>), or null.</summary>
    public DataEgress? ActivityEgress { get; private set; }

    /// <summary>Why waiting recordings can't be processed yet (settings incomplete), or null.</summary>
    public string? SetupProblem { get; private set; }

    public async Task StartAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        var store = await _store.Value;

        // This process is the only runner, so any lease left is from a run that was killed.
        await store.ReleaseAllLeasesAsync(_timeProvider.GetUtcNow());
        _inbox.DeleteInterruptedCopies();

        _ = Task.Run(async () => await CheckPeriodicallyAsync());
        await ProcessPendingAsync();
    }

    /// <summary>Processes everything in the inbox that is new, interrupted, forced or due for a retry.</summary>
    public async Task ProcessPendingAsync()
    {
        if (!await _gate.WaitAsync(0))
        {
            // A run is going; it will look again when it finishes.
            _runAgain = true;
            return;
        }

        try
        {
            do
            {
                _runAgain = false;
                await Task.Run(async () => await ProcessInboxOnceAsync());
            }
            while (_runAgain);
        }
        finally
        {
            SetActivity(null, null);
            _gate.Release();
        }
    }

    /// <summary>The user asked to try again now: ignore the retry schedule and permanent failures.</summary>
    public async Task RetryAsync(string inboxId)
    {
        lock (_forcedLock)
        {
            _forced.Add(inboxId);
        }

        await ProcessPendingAsync();
    }

    public async Task RemoveAsync(string inboxId)
    {
        await Task.Run(() => _inbox.Remove(inboxId));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<IReadOnlyList<RecordingRow>> GetRowsAsync()
    {
        var store = await _store.Value;
        var records = await store.ListAsync();
        var inbox = await _inbox.ListAsync();
        var now = _timeProvider.GetUtcNow();
        var rows = new List<RecordingRow>();

        var known = records.Select(r => r.SourceId).ToHashSet();
        foreach (var waiting in inbox.Where(i => !known.Contains(i.SourceId)).Reverse())
        {
            rows.Add(new RecordingRow(waiting.SourceId, waiting.DisplayName, "Waiting", SetupProblem, false, true));
        }

        foreach (var record in records.Take(200))
        {
            var inInbox = _inbox.Contains(record.SourceId);
            var leased = record.LeaseUntil > now;
            var inboxId = inInbox ? record.SourceId : null;
            rows.Add(record.Status switch
            {
                ProcessingStatus.Completed => new RecordingRow(inboxId, record.DisplayName, "Done", record.OutputLocation, false, false),
                ProcessingStatus.Failed when record.NextAttemptAt is { } next => new RecordingRow(
                    inboxId, record.DisplayName, $"Will try again at {next.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)}", record.LastError?.Message, inInbox, inInbox),
                ProcessingStatus.Failed => new RecordingRow(
                    inboxId, record.DisplayName, "Failed", record.LastError?.Message, inInbox, inInbox),
                _ when leased => new RecordingRow(inboxId, record.DisplayName, "Working…", null, false, false),
                _ => new RecordingRow(inboxId, record.DisplayName, "Waiting", SetupProblem, false, inInbox),
            });
        }

        return rows;
    }

    /// <summary>The data each step will send, from the current settings, for the app to show up front.</summary>
    public IReadOnlyList<DataEgress> DescribeDataEgress()
    {
        var services = BuildServices(transcriptionKey: null, summaryKey: null);
        if (services.IsFailure)
        {
            return [];
        }

        var (transcriber, summarizer) = services.Value;
        return new[] { transcriber.Egress, summarizer.Egress }.OfType<DataEgress>().ToList();
    }

    private async Task CheckPeriodicallyAsync()
    {
        using var timer = new PeriodicTimer(CheckInterval, _timeProvider);
        while (await timer.WaitForNextTickAsync())
        {
            try
            {
                await ProcessPendingAsync();
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"MindRecord: periodic check failed: {exception}");
            }
        }
    }

    private async Task ProcessInboxOnceAsync()
    {
        var store = await _store.Value;
        var processor = new RecordingProcessor(store, _timeProvider);
        var records = (await store.ListAsync()).GroupBy(r => r.SourceId).ToDictionary(g => g.Key, g => g.First());

        foreach (var recording in await _inbox.ListAsync())
        {
            bool force;
            lock (_forcedLock)
            {
                force = _forced.Remove(recording.SourceId);
            }

            records.TryGetValue(recording.SourceId, out var record);
            if (!force && !IsDue(record))
            {
                if (record?.Status == ProcessingStatus.Completed)
                {
                    _inbox.Remove(recording.SourceId);
                }

                continue;
            }

            var request = await BuildRequestAsync(recording, force);
            if (request.IsFailure)
            {
                SetupProblem = request.Error.Message;
                Changed?.Invoke(this, EventArgs.Empty);
                return;
            }

            SetupProblem = null;
            var progress = new InlineProgress(p => SetActivity(Describe(p.Stage, recording), p.Egress));
            Result<ProcessingOutcome> result;
            try
            {
                result = await processor.ProcessAsync(request.Value, progress);
            }
            catch (Exception exception)
            {
                // Already recorded as a failure by the processor; keep going with the rest.
                System.Diagnostics.Debug.WriteLine($"MindRecord: processing failed: {exception}");
                continue;
            }

            if (result.IsSuccess && result.Value.SkipReason is null or SkipReason.AlreadyCompleted)
            {
                _inbox.Remove(recording.SourceId);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool IsDue(ProcessingRecord? record)
    {
        if (record is null)
        {
            return true;
        }

        var now = _timeProvider.GetUtcNow();
        return record.Status switch
        {
            ProcessingStatus.Completed => false,
            ProcessingStatus.Failed => record.NextAttemptAt <= now,
            _ => record.LeaseUntil is null || record.LeaseUntil <= now,
        };
    }

    private async Task<Result<ProcessingRequest>> BuildRequestAsync(RecordingInfo recording, bool force)
    {
        var services = BuildServices(await _settings.GetTranscriptionKeyAsync(), await _settings.GetSummaryKeyAsync());
        if (services.IsFailure)
        {
            return services.Error;
        }

        var prompt = PromptTemplate.Create(_settings.PromptId, _settings.PromptName, _settings.PromptInstructions, _settings.PromptIncludesTranscript);
        if (prompt.IsFailure)
        {
            return Setup($"Prompt: {prompt.Error.Message}");
        }

        var folderUri = _settings.FolderUri;
        if (folderUri is null)
        {
            return Setup("Choose a notes folder in Settings.");
        }

        if (!_storage.HasFolderAccess(folderUri))
        {
            return Setup("MindRecord no longer has access to the notes folder. Choose it again in Settings.");
        }

        var destination = _storage.CreateDestination(folderUri, _settings.FolderName ?? "Notes");
        var (transcriber, summarizer) = services.Value;
        return new ProcessingRequest(_inbox, recording, transcriber, summarizer, prompt.Value, destination, force);
    }

    private Result<(ITranscriber Transcriber, ISummarizer Summarizer)> BuildServices(string? transcriptionKey, string? summaryKey)
    {
        var sttEndpoint = ServiceEndpoint.Create(_settings.TranscriptionUrl);
        if (sttEndpoint.IsFailure)
        {
            return Setup($"Transcription service: {sttEndpoint.Error.Message}");
        }

        var llmEndpoint = ServiceEndpoint.Create(_settings.SummaryUrl);
        if (llmEndpoint.IsFailure)
        {
            return Setup($"Summary service: {llmEndpoint.Error.Message}");
        }

        if (string.IsNullOrWhiteSpace(_settings.TranscriptionModel) || string.IsNullOrWhiteSpace(_settings.SummaryModel))
        {
            return Setup("Enter both model names in Settings.");
        }

        var maxBytes = _settings.TranscriptionMaxMegabytes > 0 ? _settings.TranscriptionMaxMegabytes * 1024L * 1024L : (long?)null;
        var transcriber = new WhisperApiTranscriber(
            _httpClient,
            new AiServiceSettings(sttEndpoint.Value, _settings.TranscriptionModel, ApiKey.FromString(transcriptionKey)),
            _settings.TranscriptionLanguage,
            maxBytes);
        var summarizer = new ChatCompletionsSummarizer(
            _httpClient,
            new AiServiceSettings(llmEndpoint.Value, _settings.SummaryModel, ApiKey.FromString(summaryKey)));

        return Result.Success<(ITranscriber Transcriber, ISummarizer Summarizer)>((transcriber, summarizer));
    }

    private static Error Setup(string message)
    {
        return Error.Permanent("setup.incomplete", message);
    }

    private static string Describe(ProcessingStage stage, RecordingInfo recording)
    {
        return stage switch
        {
            ProcessingStage.Checking => $"Checking {recording.DisplayName}",
            ProcessingStage.Transcribing => $"Transcribing {recording.DisplayName}",
            ProcessingStage.Summarizing => $"Summarising {recording.DisplayName}",
            ProcessingStage.Writing => $"Writing the note for {recording.DisplayName}",
            _ => recording.DisplayName,
        };
    }

    private void SetActivity(string? activity, DataEgress? egress)
    {
        Activity = activity;
        ActivityEgress = egress;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class InlineProgress(Action<ProcessingProgress> report) : IProgress<ProcessingProgress>
    {
        public void Report(ProcessingProgress value)
        {
            report(value);
        }
    }
}
