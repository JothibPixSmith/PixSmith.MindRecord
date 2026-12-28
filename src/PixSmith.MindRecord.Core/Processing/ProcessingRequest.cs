using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Services;
using PixSmith.MindRecord.Core.Summarization;
using PixSmith.MindRecord.Core.Transcription;

namespace PixSmith.MindRecord.Core.Processing;

/// <param name="Force">
/// The user asked for it by hand: ignore the retry schedule and permanent failures, and
/// process a completed recording again (with a fresh summary, so a new prompt applies).
/// </param>
public sealed record ProcessingRequest(
    IRecordingSource Source,
    RecordingInfo Recording,
    ITranscriber Transcriber,
    ISummarizer Summarizer,
    PromptTemplate Prompt,
    IDestination Destination,
    bool Force = false)
{
    /// <summary>Every step that will send data off the phone, in order, for the app to show first.</summary>
    public IReadOnlyList<DataEgress> DataEgress =>
        new[] { Transcriber.Egress, Summarizer.Egress, Destination.Egress }.OfType<DataEgress>().ToList();
}
