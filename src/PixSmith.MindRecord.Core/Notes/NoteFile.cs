namespace PixSmith.MindRecord.Core.Notes;

/// <param name="FileName">A safe file name ending in ".md".</param>
public sealed record NoteFile(string FileName, string Content);
