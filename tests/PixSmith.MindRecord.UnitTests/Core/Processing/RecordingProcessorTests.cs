using Microsoft.Extensions.Time.Testing;
using Moq;
using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Processing;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;
using PixSmith.MindRecord.Core.Summarization;
using PixSmith.MindRecord.Core.Transcription;
using PixSmith.MindRecord.UnitTests.TestSupport;

namespace PixSmith.MindRecord.UnitTests.Core.Processing;

/// <summary>Runs the processor against the real SQLite store, with the network steps mocked.</summary>
public sealed class RecordingProcessorTests : IAsyncLifetime
{
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 27, 18, 30, 0, TimeSpan.FromHours(1));
    private static readonly DataEgress TranscriberEgress = DataEgress.For(ServiceEndpoint.Create("https://stt.example.com/v1").Value, "the audio recording", "transcription");
    private static readonly DataEgress SummarizerEgress = DataEgress.For(ServiceEndpoint.Create("https://llm.example.com/v1").Value, "the transcript and your prompt", "summarising");

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryRecordingSource _source = new();
    private readonly Mock<ITranscriber> _transcriber = new();
    private readonly Mock<ISummarizer> _summarizer = new();
    private readonly Mock<IDestination> _destination = new();
    private readonly List<NoteFile> _written = [];
    private readonly PromptTemplate _prompt = PromptTemplate.Create(Guid.NewGuid(), "Minutes", "Minutes for {{title}} on {{date}}.").Value;

    private TempDatabase _database = null!;
    private RecordingProcessor _processor = null!;

    public RecordingProcessorTests()
    {
        _transcriber.SetupGet(t => t.Egress).Returns(TranscriberEgress);
        _transcriber
            .Setup(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(new Transcript("We agreed to ship on Friday.")));

        _summarizer.SetupGet(s => s.Egress).Returns(SummarizerEgress);
        _summarizer
            .Setup(s => s.SummarizeAsync(It.IsAny<SummaryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success("- Ship on Friday"));

        _destination.SetupGet(d => d.Egress).Returns((DataEgress?)null);
        _destination
            .Setup(d => d.WriteNoteAsync(It.IsAny<NoteFile>(), It.IsAny<CancellationToken>()))
            .Callback<NoteFile, CancellationToken>((note, _) => _written.Add(note))
            .ReturnsAsync((NoteFile note, CancellationToken _) => Result.Success($"Vault/{note.FileName}"));
    }

    private IProcessingStore Store => _database.Store;

    public async Task InitializeAsync()
    {
        _database = await TempDatabase.CreateAsync();
        _processor = new RecordingProcessor(_database.Store, _time, new RetryPolicy { MaxAttempts = 3, BaseDelay = TimeSpan.FromMinutes(1) });
    }

    public async Task DisposeAsync()
    {
        await _database.DisposeAsync();
    }

    private ProcessingRequest Request(RecordingInfo recording, bool force = false, PromptTemplate? prompt = null)
    {
        return new ProcessingRequest(_source, recording, _transcriber.Object, _summarizer.Object, prompt ?? _prompt, _destination.Object, force);
    }

    private static string Fingerprint(byte[] content)
    {
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content));
    }

    [Fact]
    public async Task ProcessAsync_NewRecording_WritesNoteAndCompletes()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("Team sync.mp3", audio, RecordedAt);

        var result = await _processor.ProcessAsync(Request(recording));

        result.IsSuccess.Should().BeTrue();
        result.Value.WasSkipped.Should().BeFalse();
        result.Value.Record!.Status.Should().Be(ProcessingStatus.Completed);
        result.Value.Record.OutputLocation.Should().Be("Vault/2026-12-27 1830 Team sync.md");
        result.Value.Record.Transcript.Should().BeNull("intermediate text is dropped once the note exists");
        result.Value.Record.Fingerprint.Should().Be(Fingerprint(audio));

        var note = _written.Should().ContainSingle().Subject;
        note.FileName.Should().Be("2026-12-27 1830 Team sync.md");
        note.Content.Should().Contain("prompt: \"Minutes\"")
            .And.Contain("recorded: 2026-12-27T18:30:00+01:00")
            .And.Contain("processed: 2026-12-28T09:00:00+00:00")
            .And.Contain("- Ship on Friday")
            .And.Contain("## Transcript\n\nWe agreed to ship on Friday.");
    }

    [Fact]
    public async Task ProcessAsync_SendsRenderedPromptAndTranscriptToSummarizer()
    {
        var recording = _source.Add("Team sync.mp3", TestAudio.Mp3(), RecordedAt);

        await _processor.ProcessAsync(Request(recording));

        _summarizer.Verify(s => s.SummarizeAsync(
            new SummaryRequest("Minutes for Team sync on 2026-12-27.", "We agreed to ship on Friday."),
            It.IsAny<CancellationToken>()));
        _transcriber.Verify(t => t.TranscribeAsync(It.Is<AudioUpload>(a => a.SizeBytes == TestAudio.Mp3().Length), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task ProcessAsync_ReportsStagesAndLabelsOutgoingData()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        var reported = new List<ProcessingProgress>();

        await _processor.ProcessAsync(Request(recording), new SynchronousProgress(reported.Add));

        reported.Should().Equal(
            new ProcessingProgress(ProcessingStage.Checking, null),
            new ProcessingProgress(ProcessingStage.Transcribing, TranscriberEgress),
            new ProcessingProgress(ProcessingStage.Summarizing, SummarizerEgress),
            new ProcessingProgress(ProcessingStage.Writing, null));
    }

    [Fact]
    public void DataEgress_ListsOnlyStepsThatLeaveThePhone()
    {
        var request = Request(_source.Add("a.mp3", TestAudio.Mp3()));

        request.DataEgress.Should().Equal(TranscriberEgress, SummarizerEgress);
    }

    [Fact]
    public async Task ProcessAsync_NoLastModified_UsesProcessingTime()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3(), lastModified: null);

        await _processor.ProcessAsync(Request(recording));

        _written.Single().FileName.Should().Be("2026-12-28 0900 a.md");
    }

    [Fact]
    public async Task ProcessAsync_PromptWithoutTranscript_LeavesItOutOfNote()
    {
        var prompt = PromptTemplate.Create(Guid.NewGuid(), "Short", "Summarise.", includeTranscript: false).Value;

        await _processor.ProcessAsync(Request(_source.Add("a.mp3", TestAudio.Mp3()), prompt: prompt));

        _written.Single().Content.Should().NotContain("Transcript").And.NotContain("We agreed");
    }

    [Fact]
    public async Task ProcessAsync_SameRecordingAgain_IsSkipped()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        await _processor.ProcessAsync(Request(recording));

        var second = await _processor.ProcessAsync(Request(recording));

        second.Value.SkipReason.Should().Be(SkipReason.AlreadyCompleted);
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Once);
        _written.Should().HaveCount(1);
    }

    [Fact]
    public async Task ProcessAsync_SameAudioUnderAnotherNameAndUri_IsSkipped()
    {
        await _processor.ProcessAsync(Request(_source.Add("a.mp3", TestAudio.Mp3("same"))));

        var copy = await _processor.ProcessAsync(Request(_source.Add("Copy of a.mp3", TestAudio.Mp3("same"))));

        copy.Value.SkipReason.Should().Be(SkipReason.AlreadyCompleted);
        _written.Should().HaveCount(1);
    }

    [Fact]
    public async Task ProcessAsync_DifferentAudio_IsProcessed()
    {
        await _processor.ProcessAsync(Request(_source.Add("a.mp3", TestAudio.Mp3("one"))));

        var other = await _processor.ProcessAsync(Request(_source.Add("a.mp3", TestAudio.Mp3("two"))));

        other.Value.WasSkipped.Should().BeFalse();
        _written.Should().HaveCount(2);
    }

    [Fact]
    public async Task ProcessAsync_ForceOnCompleted_ProcessesAgainFromScratch()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        await _processor.ProcessAsync(Request(recording));

        var again = await _processor.ProcessAsync(Request(recording, force: true));

        again.Value.WasSkipped.Should().BeFalse();
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _written.Should().HaveCount(2);
    }

    [Fact]
    public async Task ProcessAsync_AnotherRunHoldsLease_IsSkipped()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        var now = _time.GetUtcNow();
        await Store.TryClaimAsync(new NewRecording(Fingerprint(audio), recording.SourceId, "a.mp3", audio.Length), now, now.AddHours(1));

        var result = await _processor.ProcessAsync(Request(recording));

        result.Value.SkipReason.Should().Be(SkipReason.InProgressElsewhere);
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_NotMp3_FailsPermanentlyWithoutUploading()
    {
        var recording = _source.Add("song.wav", TestAudio.NotMp3());

        var result = await _processor.ProcessAsync(Request(recording));

        result.Error!.Code.Should().Be(ErrorCodes.NotMp3);
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Never);
        var record = await Store.FindAsync(Fingerprint(TestAudio.NotMp3()));
        record!.Status.Should().Be(ProcessingStatus.Failed);
        record.NeedsAttention.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessAsync_SourceUnavailable_FailsWithoutRecording()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        _source.OpenFailure = Error.Permanent(ErrorCodes.SourceUnavailable, "gone");

        var result = await _processor.ProcessAsync(Request(recording));

        result.Error!.Code.Should().Be(ErrorCodes.SourceUnavailable);
        (await Store.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessAsync_SourceGoneBeforeUpload_RecordsFailure()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        _source.OpenFailure = Error.Transient(ErrorCodes.SourceUnavailable, "permission lost");
        _source.FailFromOpen = 2;

        var result = await _processor.ProcessAsync(Request(recording));

        result.Error!.Code.Should().Be(ErrorCodes.SourceUnavailable);
        (await Store.FindAsync(Fingerprint(audio)))!.Status.Should().Be(ProcessingStatus.Failed);
    }

    [Fact]
    public async Task ProcessAsync_TransientFailure_SchedulesRetryThenSucceedsWhenDue()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        _transcriber
            .SetupSequence(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<Transcript>(Error.Transient(ErrorCodes.Network, "offline")))
            .ReturnsAsync(Result.Success(new Transcript("Hello.")));

        var first = await _processor.ProcessAsync(Request(recording));
        var record = await Store.FindAsync(Fingerprint(audio));
        var early = await _processor.ProcessAsync(Request(recording));
        _time.Advance(TimeSpan.FromMinutes(1));
        var due = await Store.ListDueForRetryAsync(_time.GetUtcNow());
        var retried = await _processor.ProcessAsync(Request(recording));

        first.Error!.Code.Should().Be(ErrorCodes.Network);
        record!.AttemptCount.Should().Be(1);
        record.NextAttemptAt.Should().Be(_time.GetUtcNow());
        record.LeaseUntil.Should().BeNull();
        early.Value.SkipReason.Should().Be(SkipReason.WaitingForRetry);
        due.Should().ContainSingle(r => r.Fingerprint == Fingerprint(audio));
        retried.Value.Record!.Status.Should().Be(ProcessingStatus.Completed);
    }

    [Fact]
    public async Task ProcessAsync_SummaryFails_RetryReusesTranscript()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        _summarizer
            .SetupSequence(s => s.SummarizeAsync(It.IsAny<SummaryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<string>(Error.Transient(ErrorCodes.ServerError, "busy")))
            .ReturnsAsync(Result.Success("- Ship on Friday"));

        await _processor.ProcessAsync(Request(recording));
        _time.Advance(TimeSpan.FromMinutes(1));
        var retried = await _processor.ProcessAsync(Request(recording));

        retried.Value.Record!.Status.Should().Be(ProcessingStatus.Completed);
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Once);
        _summarizer.Verify(s => s.SummarizeAsync(It.IsAny<SummaryRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task ProcessAsync_WriteFails_RetryReusesSummary()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        _destination
            .SetupSequence(d => d.WriteNoteAsync(It.IsAny<NoteFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<string>(Error.Transient(ErrorCodes.DestinationUnavailable, "folder permission lost")))
            .ReturnsAsync(Result.Success("Vault/a.md"));

        var first = await _processor.ProcessAsync(Request(recording));
        _time.Advance(TimeSpan.FromMinutes(1));
        var retried = await _processor.ProcessAsync(Request(recording));

        first.Error!.Code.Should().Be(ErrorCodes.DestinationUnavailable);
        retried.Value.Record!.OutputLocation.Should().Be("Vault/a.md");
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Once);
        _summarizer.Verify(s => s.SummarizeAsync(It.IsAny<SummaryRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_ForceAfterFailure_ReusesTranscriptButSummarisesAgain()
    {
        var recording = _source.Add("a.mp3", TestAudio.Mp3());
        _destination
            .SetupSequence(d => d.WriteNoteAsync(It.IsAny<NoteFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<string>(Error.Permanent(ErrorCodes.DestinationUnavailable, "folder gone")))
            .ReturnsAsync(Result.Success("Vault/a.md"));
        await _processor.ProcessAsync(Request(recording));

        var forced = await _processor.ProcessAsync(Request(recording, force: true));

        forced.Value.Record!.Status.Should().Be(ProcessingStatus.Completed);
        _transcriber.Verify(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()), Times.Once);
        _summarizer.Verify(s => s.SummarizeAsync(It.IsAny<SummaryRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task ProcessAsync_PermanentFailure_IsNotRetriedUntilForced()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        _transcriber
            .SetupSequence(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<Transcript>(Error.Permanent(ErrorCodes.Unauthorized, "bad key")))
            .ReturnsAsync(Result.Success(new Transcript("Hello.")));

        await _processor.ProcessAsync(Request(recording));
        _time.Advance(TimeSpan.FromDays(1));
        var skipped = await _processor.ProcessAsync(Request(recording));
        var forced = await _processor.ProcessAsync(Request(recording, force: true));

        skipped.Value.SkipReason.Should().Be(SkipReason.FailedPermanently);
        forced.Value.Record!.Status.Should().Be(ProcessingStatus.Completed);
    }

    [Fact]
    public async Task ProcessAsync_TransientFailuresUseUpAttempts_StopsRetrying()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        _transcriber
            .Setup(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<Transcript>(Error.Transient(ErrorCodes.Network, "offline")));

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await _processor.ProcessAsync(Request(recording));
            _time.Advance(TimeSpan.FromHours(1));
        }

        var record = await Store.FindAsync(Fingerprint(audio));
        record!.AttemptCount.Should().Be(3);
        record.NextAttemptAt.Should().BeNull();
        record.NeedsAttention.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessAsync_Cancelled_ReleasesLeaseAndCountsNoAttempt()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        using var cancellation = new CancellationTokenSource();
        _transcriber
            .Setup(t => t.TranscribeAsync(It.IsAny<AudioUpload>(), It.IsAny<CancellationToken>()))
            .Returns(async (AudioUpload _, CancellationToken token) =>
            {
                await cancellation.CancelAsync();
                token.ThrowIfCancellationRequested();
                return Result.Success(new Transcript("never"));
            });

        var act = async () => await _processor.ProcessAsync(Request(recording), cancellationToken: cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        var record = await Store.FindAsync(Fingerprint(audio));
        record!.Status.Should().Be(ProcessingStatus.Pending);
        record.AttemptCount.Should().Be(0);
        record.LeaseUntil.Should().BeNull();
    }

    [Fact]
    public async Task ProcessAsync_UnexpectedException_RecordsFailureAndRethrows()
    {
        var audio = TestAudio.Mp3();
        var recording = _source.Add("a.mp3", audio);
        _summarizer
            .Setup(s => s.SummarizeAsync(It.IsAny<SummaryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var act = async () => await _processor.ProcessAsync(Request(recording));

        await act.Should().ThrowAsync<InvalidOperationException>();
        var record = await Store.FindAsync(Fingerprint(audio));
        record!.Status.Should().Be(ProcessingStatus.Failed);
        record.LastError!.Code.Should().Be(ErrorCodes.Unexpected);
        record.LeaseUntil.Should().BeNull();
        record.Transcript.Should().Be("We agreed to ship on Friday.");
    }

    /// <summary>Progress&lt;T&gt; posts to the thread pool; this reports inline so the order is exact.</summary>
    private sealed class SynchronousProgress(Action<ProcessingProgress> report) : IProgress<ProcessingProgress>
    {
        public void Report(ProcessingProgress value)
        {
            report(value);
        }
    }
}
