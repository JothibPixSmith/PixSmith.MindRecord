namespace PixSmith.MindRecord.Core.Processing;

/// <summary>Stored as integers: never renumber.</summary>
public enum ProcessingStatus
{
    Pending = 0,
    Transcribed = 1,
    Summarized = 2,
    Completed = 3,
    Failed = 4,
}
