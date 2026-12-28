namespace PixSmith.MindRecord.Core.Notes;

/// <param name="Transcript">Included in the note when not null.</param>
public sealed record NoteContent(
    string Title,
    DateTimeOffset RecordedAt,
    DateTimeOffset ProcessedAt,
    string SourceFileName,
    string PromptName,
    string Summary,
    string? Transcript);
