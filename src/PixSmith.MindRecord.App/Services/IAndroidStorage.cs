using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Recordings;

namespace PixSmith.MindRecord.App.Services;

public sealed record FolderChoice(string Uri, string Name);

/// <summary>The Storage Access Framework: pickers, persisted folder permissions, writing notes.</summary>
public interface IAndroidStorage
{
    /// <summary>Opens the system folder picker and keeps read/write permission to the chosen folder.</summary>
    Task<FolderChoice?> PickFolderAsync();

    void ReleaseFolder(string folderUri);

    bool HasFolderAccess(string folderUri);

    IDestination CreateDestination(string folderUri, string folderName);

    /// <summary>Opens the system file picker and copies the chosen recordings into the inbox.</summary>
    Task<IReadOnlyList<RecordingInfo>> PickRecordingsAsync();
}
