using Android.Content;
using Android.Database;
using Android.Provider;
using PixSmith.MindRecord.App.Services;
using PixSmith.MindRecord.Core.Notes;
using PixSmith.MindRecord.Core.Recordings;
using AUri = Android.Net.Uri;

namespace PixSmith.MindRecord.App;

/// <summary><see cref="IAndroidStorage"/> on the Storage Access Framework.</summary>
public sealed class AndroidStorage : IAndroidStorage
{
    private const int PickFolderRequest = 4101;
    private const int PickRecordingsRequest = 4102;
    private const ActivityFlags ReadWrite = ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission;

    private readonly Inbox _inbox;

    public AndroidStorage(Inbox inbox)
    {
        _inbox = inbox;
    }

    private static ContentResolver Resolver =>
        Platform.AppContext.ContentResolver ?? throw new InvalidOperationException("No content resolver.");

    public async Task<FolderChoice?> PickFolderAsync()
    {
        var intent = new Intent(Intent.ActionOpenDocumentTree);
        intent.AddFlags(ReadWrite | ActivityFlags.GrantPersistableUriPermission | ActivityFlags.GrantPrefixUriPermission);

        var result = await ActivityResults.StartAsync(intent, PickFolderRequest);
        var treeUri = result?.Data;
        if (treeUri is null)
        {
            return null;
        }

        // Keeps access across restarts and reboots, without any storage permission.
        Resolver.TakePersistableUriPermission(treeUri, ReadWrite);

        var folderDocument = DocumentsContract.BuildDocumentUriUsingTree(treeUri, DocumentsContract.GetTreeDocumentId(treeUri));
        var name = folderDocument is null ? null : QueryString(folderDocument, IOpenableColumns.DisplayName);
        return new FolderChoice(treeUri.ToString() ?? string.Empty, name ?? "Notes folder");
    }

    public void ReleaseFolder(string folderUri)
    {
        try
        {
            Resolver.ReleasePersistableUriPermission(AUri.Parse(folderUri)!, ReadWrite);
        }
        catch (Java.Lang.SecurityException)
        {
            // Already gone.
        }
    }

    public bool HasFolderAccess(string folderUri)
    {
        return Resolver.PersistedUriPermissions.Any(p =>
            p.Uri?.ToString() == folderUri && p.IsReadPermission && p.IsWritePermission);
    }

    public IDestination CreateDestination(string folderUri, string folderName)
    {
        return new SafFolderDestination(Resolver, AUri.Parse(folderUri)!, folderName);
    }

    public async Task<IReadOnlyList<RecordingInfo>> PickRecordingsAsync()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("audio/*");
        intent.PutExtra(Intent.ExtraAllowMultiple, true);

        var result = await ActivityResults.StartAsync(intent, PickRecordingsRequest);
        if (result is null)
        {
            return [];
        }

        var uris = new List<AUri>();
        if (result.ClipData is { } clip)
        {
            for (var i = 0; i < clip.ItemCount; i++)
            {
                if (clip.GetItemAt(i)?.Uri is { } uri)
                {
                    uris.Add(uri);
                }
            }
        }
        else if (result.Data is { } single)
        {
            uris.Add(single);
        }

        return await ImportAsync(uris);
    }

    /// <summary>
    /// Copies content URIs into the inbox. Call it while the URI permission is still granted
    /// (during the pick result or the share intent).
    /// </summary>
    public async Task<IReadOnlyList<RecordingInfo>> ImportAsync(IEnumerable<AUri> uris)
    {
        var imported = new List<RecordingInfo>();
        foreach (var uri in uris)
        {
            var name = QueryString(uri, IOpenableColumns.DisplayName) ?? "Recording.mp3";
            var modified = QueryLong(uri, DocumentsContract.Document.ColumnLastModified);
            var lastModified = modified is > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(modified.Value).ToLocalTime() : (DateTimeOffset?)null;

            await using var input = Resolver.OpenInputStream(uri) ?? throw new IOException($"Could not open {name}.");
            imported.Add(await _inbox.AddAsync(input, name, lastModified));
        }

        return imported;
    }

    /// <summary>Reads one column; providers differ in which columns they have, so a missing one is null.</summary>
    internal static string? QueryString(AUri uri, string column)
    {
        using var cursor = Query(uri);
        if (cursor is null || !cursor.MoveToFirst())
        {
            return null;
        }

        var index = cursor.GetColumnIndex(column);
        return index < 0 || cursor.IsNull(index) ? null : cursor.GetString(index);
    }

    private static long? QueryLong(AUri uri, string column)
    {
        using var cursor = Query(uri);
        if (cursor is null || !cursor.MoveToFirst())
        {
            return null;
        }

        var index = cursor.GetColumnIndex(column);
        return index < 0 || cursor.IsNull(index) ? null : cursor.GetLong(index);
    }

    private static ICursor? Query(AUri uri)
    {
        try
        {
            // A null projection: asking for a column a provider lacks can throw.
            return Resolver.Query(uri, null, null, null, null);
        }
        catch (Java.Lang.Exception)
        {
            return null;
        }
    }
}
