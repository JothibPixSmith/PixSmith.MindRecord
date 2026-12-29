using System.Text.Json;
using System.Text.Json.Serialization;
using PixSmith.MindRecord.Core.Recordings;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.App.Services;

/// <summary>
/// Recordings waiting to be processed, copied into the app's private storage as soon as they are
/// picked or shared. Android's permission to read a shared file ends with the sharing activity,
/// so working from a copy is what makes later retries possible. A copy is deleted once its note
/// is written. This is app-private storage, so System.IO is right here (unlike the notes folder).
/// </summary>
public sealed class Inbox : IRecordingSource
{
    private readonly string _directory = Path.Combine(FileSystem.AppDataDirectory, "inbox");
    private readonly TimeProvider _timeProvider;

    public Inbox(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        Directory.CreateDirectory(_directory);
    }

    public async Task<RecordingInfo> AddAsync(Stream content, string displayName, DateTimeOffset? lastModified, CancellationToken cancellationToken = default)
    {
        var id = Guid.NewGuid().ToString("N");
        var audioPath = AudioPath(id);
        try
        {
            await using (var file = File.Create(audioPath))
            {
                await content.CopyToAsync(file, cancellationToken);
            }

            // The metadata is written last: an audio file without it is an interrupted copy.
            var entry = new InboxEntry(displayName, lastModified, _timeProvider.GetUtcNow());
            await File.WriteAllTextAsync(MetadataPath(id), JsonSerializer.Serialize(entry, InboxJsonContext.Default.InboxEntry), cancellationToken);
            return ToInfo(id, entry, new FileInfo(audioPath).Length);
        }
        catch
        {
            File.Delete(audioPath);
            throw;
        }
    }

    public async Task<IReadOnlyList<RecordingInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        var items = new List<(RecordingInfo Info, DateTimeOffset AddedAt)>();
        foreach (var metadataPath in Directory.EnumerateFiles(_directory, "*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(metadataPath);
            var audio = new FileInfo(AudioPath(id));
            if (!audio.Exists)
            {
                File.Delete(metadataPath);
                continue;
            }

            InboxEntry? entry;
            try
            {
                entry = JsonSerializer.Deserialize(await File.ReadAllTextAsync(metadataPath, cancellationToken), InboxJsonContext.Default.InboxEntry);
            }
            catch (JsonException)
            {
                entry = null;
            }

            entry ??= new InboxEntry("Recording.mp3", null, audio.LastWriteTimeUtc);
            items.Add((ToInfo(id, entry, audio.Length), entry.AddedAt));
        }

        return items.OrderBy(i => i.AddedAt).Select(i => i.Info).ToList();
    }

    public Result<Stream> OpenRead(RecordingInfo recording)
    {
        var path = AudioPath(recording.SourceId);
        if (!File.Exists(path))
        {
            return Error.Permanent(ErrorCodes.SourceUnavailable, $"The copy of \"{recording.DisplayName}\" is gone. Share or pick it again.");
        }

        return File.OpenRead(path);
    }

    /// <summary>Opening a private file has no async work: this only wraps <see cref="OpenRead"/>.</summary>
    public async Task<Result<Stream>> OpenReadAsync(RecordingInfo recording, CancellationToken cancellationToken = default)
    {
        return await Task.FromResult(OpenRead(recording));
    }

    public bool Contains(string sourceId)
    {
        return File.Exists(AudioPath(sourceId));
    }

    public void Remove(string sourceId)
    {
        File.Delete(AudioPath(sourceId));
        File.Delete(MetadataPath(sourceId));
    }

    /// <summary>Deletes audio left behind by a copy that was interrupted.</summary>
    public void DeleteInterruptedCopies()
    {
        foreach (var audioPath in Directory.EnumerateFiles(_directory, "*.mp3"))
        {
            if (!File.Exists(Path.ChangeExtension(audioPath, ".json")))
            {
                File.Delete(audioPath);
            }
        }
    }

    private string AudioPath(string id)
    {
        return Path.Combine(_directory, SafeId(id) + ".mp3");
    }

    private string MetadataPath(string id)
    {
        return Path.Combine(_directory, SafeId(id) + ".json");
    }

    private static string SafeId(string id)
    {
        // IDs are GUIDs this class made; refuse anything that could leave the folder.
        if (!Guid.TryParseExact(id, "N", out _))
        {
            throw new ArgumentException("Not an inbox ID.", nameof(id));
        }

        return id;
    }

    private static RecordingInfo ToInfo(string id, InboxEntry entry, long size)
    {
        return new RecordingInfo(id, entry.DisplayName, size, entry.LastModified);
    }
}

internal sealed record InboxEntry(string DisplayName, DateTimeOffset? LastModified, DateTimeOffset AddedAt);

[JsonSerializable(typeof(InboxEntry))]
internal sealed partial class InboxJsonContext : JsonSerializerContext;
