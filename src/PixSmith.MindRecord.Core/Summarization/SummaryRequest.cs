namespace PixSmith.MindRecord.Core.Summarization;

/// <param name="Instructions">The rendered prompt (system message).</param>
/// <param name="Transcript">The transcript (user message).</param>
public sealed record SummaryRequest(string Instructions, string Transcript);
