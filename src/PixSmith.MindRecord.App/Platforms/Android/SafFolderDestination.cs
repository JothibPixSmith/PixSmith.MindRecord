using System.Text;
using Android.Content;
using Android.Provider;
using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Core.Services;
using AUri = Android.Net.Uri;

namespace PixSmith.MindRecord.App;

/// <summary>
/// Writes notes into the folder the user picked, through the Storage Access Framework (not
/// System.IO). The provider gives a taken name a " (1)" suffix, so nothing is overwritten.
/// </summary>
internal sealed class SafFolderDestination : IDestination
{
    private const string MarkdownMimeType = "text/markdown";

    private readonly ContentResolver _resolver;
    private readonly AUri _treeUri;
    private readonly string _folderName;

    public SafFolderDestination(ContentResolver resolver, AUri treeUri, string folderName)
    {
        _resolver = resolver;
        _treeUri = treeUri;
        _folderName = folderName;
    }

    /// <summary>Writes on the phone. (A synced vault leaves the phone through its own sync app.)</summary>
    public DataEgress? Egress => null;

    public async Task<Result<string>> WriteNoteAsync(NoteFile note, CancellationToken cancellationToken = default)
    {
        AUri? document;
        try
        {
            var folder = DocumentsContract.BuildDocumentUriUsingTree(_treeUri, DocumentsContract.GetTreeDocumentId(_treeUri));
            document = folder is null ? null : DocumentsContract.CreateDocument(_resolver, folder, MarkdownMimeType, note.FileName);
        }
        catch (Exception exception) when (exception is Java.Lang.Exception or IOException)
        {
            return Unavailable($"Could not create the note in {_folderName}: {exception.Message}");
        }

        if (document is null)
        {
            return Unavailable($"Could not create the note in {_folderName}. Does the folder still exist?");
        }

        try
        {
            await using var output = _resolver.OpenOutputStream(document, "wt") ?? throw new IOException("No output stream.");
            await output.WriteAsync(Encoding.UTF8.GetBytes(note.Content), cancellationToken);
        }
        catch (Exception exception) when (exception is Java.Lang.Exception or IOException)
        {
            TryDelete(document);
            return Error.Transient(ErrorCodes.DestinationUnavailable, $"Could not write the note: {exception.Message}");
        }
        catch
        {
            TryDelete(document);
            throw;
        }

        var writtenName = AndroidStorage.QueryString(document, IOpenableColumns.DisplayName) ?? note.FileName;
        return $"{_folderName}/{writtenName}";
    }

    private static Error Unavailable(string message)
    {
        // Needs the user (folder deleted or access revoked): not worth retrying on a timer.
        return Error.Permanent(ErrorCodes.DestinationUnavailable, message);
    }

    private void TryDelete(AUri document)
    {
        try
        {
            DocumentsContract.DeleteDocument(_resolver, document);
        }
        catch (Java.Lang.Exception)
        {
            // Best effort: a half-written note is better than hiding the original error.
        }
    }
}
