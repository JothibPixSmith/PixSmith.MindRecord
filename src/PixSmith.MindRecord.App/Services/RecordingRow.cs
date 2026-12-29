namespace PixSmith.MindRecord.App.Services;

/// <summary>One line in the recordings list.</summary>
public sealed record RecordingRow(string? InboxId, string Title, string Status, string? Detail, bool CanRetry, bool CanRemove)
{
    public bool HasDetail => !string.IsNullOrEmpty(Detail);
}
