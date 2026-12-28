using Microsoft.Data.Sqlite;
using PixSmith.MindRecord.Storage;

namespace PixSmith.MindRecord.UnitTests.TestSupport;

/// <summary>A real SQLite file in the temp folder, deleted afterwards.</summary>
internal sealed class TempDatabase : IAsyncDisposable
{
    private TempDatabase(string path, SqliteProcessingStore store)
    {
        Path = path;
        Store = store;
    }

    public string Path { get; }

    public SqliteProcessingStore Store { get; }

    public static async Task<TempDatabase> CreateAsync()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"mindrecord-test-{Guid.NewGuid():N}.db");
        var store = await SqliteProcessingStore.OpenAsync(path);
        return new TempDatabase(path, store);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(Path + suffix);
        }

        return ValueTask.CompletedTask;
    }
}
