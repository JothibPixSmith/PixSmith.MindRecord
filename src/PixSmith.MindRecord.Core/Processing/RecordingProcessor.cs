using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Summarization;
using PixSmith.MindRecord.Core.Transcription;

namespace PixSmith.MindRecord.Core.Processing;

/// <summary>
/// Runs one recording through transcribe → summarise → write, at most once per distinct audio
/// file, saving each step so a retry resumes where the last attempt stopped.
/// </summary>
public sealed class RecordingProcessor
{
    /// <summary>Long enough for a slow transcription; a crashed run's lease expires after this.</summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromHours(2);

    private readonly IProcessingStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly RetryPolicy _retryPolicy;

    public RecordingProcessor(IProcessingStore store, TimeProvider timeProvider, RetryPolicy? retryPolicy = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _store = store;
        _timeProvider = timeProvider;
        _retryPolicy = retryPolicy ?? RetryPolicy.Default;
    }

    /// <summary>
    /// Succeeds when the note was written or the recording was skipped (see
    /// <see cref="ProcessingOutcome.SkipReason"/>); fails with the error that stopped it, which
    /// is also saved with a retry time if a retry could help. Cancelling leaves the saved
    /// progress in place and counts no attempt.
    /// </summary>
    public async Task<Result<ProcessingOutcome>> ProcessAsync(
        ProcessingRequest request,
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        progress?.Report(new ProcessingProgress(ProcessingStage.Checking, null));

        var fingerprint = await FingerprintAsync(request, cancellationToken);
        if (fingerprint.IsFailure)
        {
            return fingerprint.Error;
        }

        var fp = fingerprint.Value;
        var now = Now();
        var newRecording = new NewRecording(fp.Sha256, request.Recording.SourceId, request.Recording.DisplayName, fp.SizeBytes);
        var record = await _store.TryClaimAsync(newRecording, now, now + LeaseDuration, cancellationToken);
        if (record is null)
        {
            var current = await _store.FindAsync(fp.Sha256, cancellationToken);
            return new ProcessingOutcome(current, SkipReason.InProgressElsewhere);
        }

        var skip = SkipReasonFor(record, request.Force, now);
        if (skip is not null)
        {
            await _store.ReleaseAsync(fp.Sha256, Now(), CancellationToken.None);
            return new ProcessingOutcome(record, skip);
        }

        try
        {
            return await RunClaimedAsync(request, fp, record, progress, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await _store.ReleaseAsync(fp.Sha256, Now(), CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            // A bug or an infrastructure fault: record it so the item isn't stuck behind its
            // lease and the user sees it, then let it surface.
            var error = Error.Permanent(ErrorCodes.Unexpected, $"Something went wrong: {exception.Message}");
            await _store.MarkFailedAsync(fp.Sha256, error, AttemptsBefore(record) + 1, null, Now(), CancellationToken.None);
            throw;
        }
    }

    private async Task<Result<ProcessingOutcome>> RunClaimedAsync(
        ProcessingRequest request,
        RecordingFingerprint fp,
        ProcessingRecord record,
        IProgress<ProcessingProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (!fp.LooksLikeMp3)
        {
            return await FailAsync(record, Error.Permanent(ErrorCodes.NotMp3, $"\"{request.Recording.DisplayName}\" is not an MP3 file."));
        }

        var isRerun = record.Status == ProcessingStatus.Completed;
        var transcript = isRerun ? null : record.Transcript;
        var summary = isRerun || request.Force ? null : record.Summary;
        var recordedAt = request.Recording.LastModified ?? Now();

        if (transcript is null)
        {
            progress?.Report(new ProcessingProgress(ProcessingStage.Transcribing, request.Transcriber.Egress));

            var opened = await request.Source.OpenReadAsync(request.Recording, cancellationToken);
            if (opened.IsFailure)
            {
                return await FailAsync(record, opened.Error);
            }

            Result<Transcript> transcribed;
            await using (var audio = opened.Value)
            {
                transcribed = await request.Transcriber.TranscribeAsync(new AudioUpload(audio, fp.SizeBytes), cancellationToken);
            }

            if (transcribed.IsFailure)
            {
                return await FailAsync(record, transcribed.Error);
            }

            transcript = transcribed.Value.Text;
            await _store.SaveTranscriptAsync(fp.Sha256, transcript, Now(), cancellationToken);
        }

        if (summary is null)
        {
            progress?.Report(new ProcessingProgress(ProcessingStage.Summarizing, request.Summarizer.Egress));

            var instructions = request.Prompt.Render(request.Recording, recordedAt);
            var summarized = await request.Summarizer.SummarizeAsync(new SummaryRequest(instructions, transcript), cancellationToken);
            if (summarized.IsFailure)
            {
                return await FailAsync(record, summarized.Error);
            }

            summary = summarized.Value;
            await _store.SaveSummaryAsync(fp.Sha256, summary, Now(), cancellationToken);
        }

        progress?.Report(new ProcessingProgress(ProcessingStage.Writing, request.Destination.Egress));

        var note = MarkdownNote.Create(new NoteContent(
            NoteNaming.TitleFrom(request.Recording.DisplayName),
            recordedAt,
            Now(),
            request.Recording.DisplayName,
            request.Prompt.Name,
            summary,
            request.Prompt.IncludeTranscript ? transcript : null));

        var written = await request.Destination.WriteNoteAsync(note, cancellationToken);
        if (written.IsFailure)
        {
            return await FailAsync(record, written.Error);
        }

        await _store.MarkCompletedAsync(fp.Sha256, written.Value, Now(), CancellationToken.None);
        var completed = await _store.FindAsync(fp.Sha256, CancellationToken.None);
        return new ProcessingOutcome(completed, null);
    }

    private static async Task<Result<RecordingFingerprint>> FingerprintAsync(ProcessingRequest request, CancellationToken cancellationToken)
    {
        var opened = await request.Source.OpenReadAsync(request.Recording, cancellationToken);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await using var stream = opened.Value;
        return await RecordingFingerprint.ComputeAsync(stream, cancellationToken);
    }

    private static SkipReason? SkipReasonFor(ProcessingRecord record, bool force, DateTimeOffset now)
    {
        if (force)
        {
            return null;
        }

        if (record.Status == ProcessingStatus.Completed)
        {
            return SkipReason.AlreadyCompleted;
        }

        if (record.Status == ProcessingStatus.Failed)
        {
            if (record.NextAttemptAt is null)
            {
                return SkipReason.FailedPermanently;
            }

            if (record.NextAttemptAt > now)
            {
                return SkipReason.WaitingForRetry;
            }
        }

        return null;
    }

    private async Task<Result<ProcessingOutcome>> FailAsync(ProcessingRecord record, Error error)
    {
        var attempts = AttemptsBefore(record) + 1;
        var now = Now();
        var next = _retryPolicy.NextAttemptAt(error, attempts, now);
        await _store.MarkFailedAsync(record.Fingerprint, error, attempts, next, now, CancellationToken.None);
        return error;
    }

    /// <summary>A completed recording processed again starts counting from zero.</summary>
    private static int AttemptsBefore(ProcessingRecord record)
    {
        return record.Status == ProcessingStatus.Completed ? 0 : record.AttemptCount;
    }

    private DateTimeOffset Now()
    {
        return _timeProvider.GetUtcNow();
    }
}
