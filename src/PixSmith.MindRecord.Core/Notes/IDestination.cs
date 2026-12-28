using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;

namespace PixSmith.MindRecord.Core.Notes;

/// <summary>
/// Where finished notes go: a folder the user picked (e.g. an Obsidian vault) through the
/// Android folder picker, with its permission kept. Implementations live in the app.
/// </summary>
public interface IDestination
{
    /// <summary>What this destination sends off the phone, or null if it writes on the device.</summary>
    DataEgress? Egress { get; }

    /// <summary>
    /// Writes the note and returns where it went (shown to the user). Must never overwrite an
    /// existing file: if the name is taken, pick another (e.g. "Name (1).md"). Fails with
    /// <see cref="ErrorCodes.DestinationUnavailable"/> if the folder or its permission is gone.
    /// </summary>
    Task<Result<string>> WriteNoteAsync(NoteFile note, CancellationToken cancellationToken = default);
}
