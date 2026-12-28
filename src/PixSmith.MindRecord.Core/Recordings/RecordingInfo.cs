namespace PixSmith.MindRecord.Core.Recordings;

/// <summary>
/// A recording as a source sees it.
/// </summary>
/// <param name="SourceId">How the source finds it again, e.g. an Android content:// URI.</param>
/// <param name="DisplayName">The file name shown to the user, e.g. "Meeting 12.mp3".</param>
/// <param name="LastModified">When the file was last written, used as the recording date if known.</param>
public sealed record RecordingInfo(
    string SourceId,
    string DisplayName,
    long? SizeBytes = null,
    DateTimeOffset? LastModified = null);
