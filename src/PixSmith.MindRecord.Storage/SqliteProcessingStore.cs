using System.Data.Common;
using Microsoft.Data.Sqlite;
using PixSmith.MindRecord.Core.Processing;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Storage;

/// <summary>
/// <see cref="IProcessingStore"/> on SQLite. Times are stored as UTC Unix milliseconds. Each call
/// opens its own (pooled) connection, so the store is safe to share between concurrent runs.
/// </summary>
public sealed class SqliteProcessingStore : IProcessingStore
{
    private const int SchemaVersion = 1;

    private const string Columns =
        "fingerprint, source_id, display_name, size_bytes, status, attempt_count, next_attempt_at, " +
        "last_error_code, last_error_message, last_error_transient, transcript, summary, output_location, " +
        "lease_until, created_at, updated_at, completed_at";

    private readonly string _connectionString;

    private SqliteProcessingStore(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>Opens (creating if needed) the database at <paramref name="databasePath"/> and brings its schema up to date.</summary>
    public static async Task<SqliteProcessingStore> OpenAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true,
            DefaultTimeout = 30,
        }.ToString();

        var store = new SqliteProcessingStore(connectionString);
        await store.MigrateAsync(cancellationToken);
        return store;
    }

    public async Task<ProcessingRecord?> FindAsync(string fingerprint, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        return await FindAsync(connection, null, fingerprint, cancellationToken);
    }

    public async Task<IReadOnlyList<ProcessingRecord>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM recordings ORDER BY updated_at DESC, fingerprint";
        return await ReadAllAsync(command, cancellationToken);
    }

    public async Task<IReadOnlyList<ProcessingRecord>> ListDueForRetryAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT {Columns} FROM recordings " +
            "WHERE status = $failed AND next_attempt_at IS NOT NULL AND next_attempt_at <= $now " +
            "AND (lease_until IS NULL OR lease_until <= $now) " +
            "ORDER BY next_attempt_at, fingerprint";
        command.Parameters.AddWithValue("$failed", (int)ProcessingStatus.Failed);
        command.Parameters.AddWithValue("$now", ToUnix(now));
        return await ReadAllAsync(command, cancellationToken);
    }

    public async Task<ProcessingRecord?> TryClaimAsync(NewRecording recording, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recording);

        await using var connection = await OpenConnectionAsync(cancellationToken);

        // BEGIN IMMEDIATE: takes the write lock up front, so two claims can't interleave.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText =
                "INSERT INTO recordings (fingerprint, source_id, display_name, size_bytes, status, attempt_count, created_at, updated_at) " +
                "VALUES ($fp, $source, $name, $size, $pending, 0, $now, $now) ON CONFLICT(fingerprint) DO NOTHING";
            insert.Parameters.AddWithValue("$fp", recording.Fingerprint);
            insert.Parameters.AddWithValue("$source", recording.SourceId);
            insert.Parameters.AddWithValue("$name", recording.DisplayName);
            insert.Parameters.AddWithValue("$size", recording.SizeBytes);
            insert.Parameters.AddWithValue("$pending", (int)ProcessingStatus.Pending);
            insert.Parameters.AddWithValue("$now", ToUnix(now));
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        int claimed;
        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText =
                "UPDATE recordings SET lease_until = $lease, source_id = $source, updated_at = $now " +
                "WHERE fingerprint = $fp AND (lease_until IS NULL OR lease_until <= $now)";
            update.Parameters.AddWithValue("$fp", recording.Fingerprint);
            update.Parameters.AddWithValue("$source", recording.SourceId);
            update.Parameters.AddWithValue("$lease", ToUnix(leaseUntil));
            update.Parameters.AddWithValue("$now", ToUnix(now));
            claimed = await update.ExecuteNonQueryAsync(cancellationToken);
        }

        var record = claimed == 1 ? await FindAsync(connection, transaction, recording.Fingerprint, cancellationToken) : null;
        await transaction.CommitAsync(cancellationToken);
        return record;
    }

    public async Task SaveTranscriptAsync(string fingerprint, string transcript, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(
            "UPDATE recordings SET transcript = $text, status = $status, updated_at = $now WHERE fingerprint = $fp",
            cancellationToken,
            ("$fp", fingerprint),
            ("$text", transcript),
            ("$status", (int)ProcessingStatus.Transcribed),
            ("$now", ToUnix(now)));
    }

    public async Task SaveSummaryAsync(string fingerprint, string summary, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(
            "UPDATE recordings SET summary = $text, status = $status, updated_at = $now WHERE fingerprint = $fp",
            cancellationToken,
            ("$fp", fingerprint),
            ("$text", summary),
            ("$status", (int)ProcessingStatus.Summarized),
            ("$now", ToUnix(now)));
    }

    public async Task MarkCompletedAsync(string fingerprint, string outputLocation, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(
            "UPDATE recordings SET status = $status, output_location = $location, completed_at = $now, updated_at = $now, " +
            "transcript = NULL, summary = NULL, lease_until = NULL, next_attempt_at = NULL, " +
            "last_error_code = NULL, last_error_message = NULL, last_error_transient = NULL " +
            "WHERE fingerprint = $fp",
            cancellationToken,
            ("$fp", fingerprint),
            ("$status", (int)ProcessingStatus.Completed),
            ("$location", outputLocation),
            ("$now", ToUnix(now)));
    }

    public async Task MarkFailedAsync(string fingerprint, Error error, int attemptCount, DateTimeOffset? nextAttemptAt, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);

        await ExecuteAsync(
            "UPDATE recordings SET status = $status, attempt_count = $attempts, next_attempt_at = $next, " +
            "last_error_code = $code, last_error_message = $message, last_error_transient = $transient, " +
            "lease_until = NULL, updated_at = $now WHERE fingerprint = $fp",
            cancellationToken,
            ("$fp", fingerprint),
            ("$status", (int)ProcessingStatus.Failed),
            ("$attempts", attemptCount),
            ("$next", nextAttemptAt is { } next ? ToUnix(next) : null),
            ("$code", error.Code),
            ("$message", error.Message),
            ("$transient", error.IsTransient ? 1 : 0),
            ("$now", ToUnix(now)));
    }

    public async Task ReleaseAsync(string fingerprint, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(
            "UPDATE recordings SET lease_until = NULL, updated_at = $now WHERE fingerprint = $fp",
            cancellationToken,
            ("$fp", fingerprint),
            ("$now", ToUnix(now)));
    }

    public async Task ReleaseAllLeasesAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(
            "UPDATE recordings SET lease_until = NULL, updated_at = $now WHERE lease_until IS NOT NULL",
            cancellationToken,
            ("$now", ToUnix(now)));
    }

    private async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        await using (var wal = connection.CreateCommand())
        {
            // Persistent per database file: readers don't block the writer.
            wal.CommandText = "PRAGMA journal_mode = WAL";
            await wal.ExecuteNonQueryAsync(cancellationToken);
        }

        long version;
        await using (var read = connection.CreateCommand())
        {
            read.CommandText = "PRAGMA user_version";
            version = (long)(await read.ExecuteScalarAsync(cancellationToken) ?? 0L);
        }

        if (version > SchemaVersion)
        {
            throw new InvalidOperationException($"The database was written by a newer version of the app (schema {version}, this app knows {SchemaVersion}).");
        }

        if (version < 1)
        {
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using var create = connection.CreateCommand();
            create.Transaction = transaction;
            create.CommandText =
                """
                CREATE TABLE recordings (
                    fingerprint          TEXT    NOT NULL PRIMARY KEY,
                    source_id            TEXT    NOT NULL,
                    display_name         TEXT    NOT NULL,
                    size_bytes           INTEGER NOT NULL,
                    status               INTEGER NOT NULL,
                    attempt_count        INTEGER NOT NULL DEFAULT 0,
                    next_attempt_at      INTEGER NULL,
                    last_error_code      TEXT    NULL,
                    last_error_message   TEXT    NULL,
                    last_error_transient INTEGER NULL,
                    transcript           TEXT    NULL,
                    summary              TEXT    NULL,
                    output_location      TEXT    NULL,
                    lease_until          INTEGER NULL,
                    created_at           INTEGER NOT NULL,
                    updated_at           INTEGER NOT NULL,
                    completed_at         INTEGER NULL
                );
                CREATE INDEX ix_recordings_retry ON recordings (status, next_attempt_at);
                PRAGMA user_version = 1;
                """;
            await create.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<ProcessingRecord?> FindAsync(SqliteConnection connection, SqliteTransaction? transaction, string fingerprint, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM recordings WHERE fingerprint = $fp";
        command.Parameters.AddWithValue("$fp", fingerprint);
        var records = await ReadAllAsync(command, cancellationToken);
        return records.Count == 0 ? null : records[0];
    }

    private static async Task<IReadOnlyList<ProcessingRecord>> ReadAllAsync(SqliteCommand command, CancellationToken cancellationToken)
    {
        var records = new List<ProcessingRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(Read(reader));
        }

        return records;
    }

    private static ProcessingRecord Read(DbDataReader reader)
    {
        Error? error = null;
        if (!reader.IsDBNull(7))
        {
            error = new Error(reader.GetString(7), reader.IsDBNull(8) ? string.Empty : reader.GetString(8), !reader.IsDBNull(9) && reader.GetInt64(9) == 1);
        }

        return new ProcessingRecord(
            Fingerprint: reader.GetString(0),
            SourceId: reader.GetString(1),
            DisplayName: reader.GetString(2),
            SizeBytes: reader.GetInt64(3),
            Status: (ProcessingStatus)reader.GetInt32(4),
            AttemptCount: reader.GetInt32(5),
            NextAttemptAt: ReadTime(reader, 6),
            LastError: error,
            Transcript: reader.IsDBNull(10) ? null : reader.GetString(10),
            Summary: reader.IsDBNull(11) ? null : reader.GetString(11),
            OutputLocation: reader.IsDBNull(12) ? null : reader.GetString(12),
            LeaseUntil: ReadTime(reader, 13),
            CreatedAt: FromUnix(reader.GetInt64(14)),
            UpdatedAt: FromUnix(reader.GetInt64(15)),
            CompletedAt: ReadTime(reader, 16));
    }

    private static DateTimeOffset? ReadTime(DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : FromUnix(reader.GetInt64(ordinal));
    }

    private static long ToUnix(DateTimeOffset value)
    {
        return value.ToUnixTimeMilliseconds();
    }

    private static DateTimeOffset FromUnix(long value)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(value);
    }
}
