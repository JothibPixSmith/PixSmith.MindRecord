using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.Core.Summarization;

/// <summary>Runs the user's prompt over a transcript and returns Markdown.</summary>
public interface ISummarizer
{
    /// <summary>What this summarizer sends off the phone, or null if it runs on the device.</summary>
    DataEgress? Egress { get; }

    Task<Result<string>> SummarizeAsync(SummaryRequest request, CancellationToken cancellationToken = default);
}
