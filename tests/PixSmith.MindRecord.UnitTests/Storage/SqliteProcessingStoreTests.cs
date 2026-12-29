using Microsoft.Data.Sqlite;
using PixSmith.MindRecord.Core.Processing;
using PixSmith.MindRecord.Core.Results;
using PixSmith.MindRecord.Storage;
using PixSmith.MindRecord.UnitTests.TestSupport;

namespace PixSmith.MindRecord.UnitTests.Storage;

public sealed class SqliteProcessingStoreTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly NewRecording Recording = new("abc123", "content://a", "Team sync.mp3", 1234);

    private TempDatabase _database = null!;

    private SqliteProcessingStore Store => _database.Store;

    public async Task InitializeAsync()
    {
        _database = await TempDatabase.CreateAsync();
    }

    public async Task DisposeAsync()
    {
        await _database.DisposeAsync();
    }

    [Fact]
    public async Task TryClaimAsync_NewRecording_InsertsPendingAndTakesLease()
    {
        var record = await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        record.Should().NotBeNull();
        record!.Fingerprint.Should().Be("abc123");
        record.SourceId.Should().Be("content://a");
        record.DisplayName.Should().Be("Team sync.mp3");
        record.SizeBytes.Should().Be(1234);
        record.Status.Should().Be(ProcessingStatus.Pending);
        record.AttemptCount.Should().Be(0);
        record.LeaseUntil.Should().Be(T0.AddHours(2));
        record.CreatedAt.Should().Be(T0);
    }

    [Fact]
    public async Task TryClaimAsync_LeaseHeld_ReturnsNull()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        var second = await Store.TryClaimAsync(Recording, T0.AddMinutes(5), T0.AddHours(3));

        second.Should().BeNull();
        (await Store.FindAsync("abc123"))!.LeaseUntil.Should().Be(T0.AddHours(2));
    }

    [Fact]
    public async Task TryClaimAsync_LeaseExpired_ClaimsAgain()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        var again = await Store.TryClaimAsync(Recording, T0.AddHours(2), T0.AddHours(4));

        again.Should().NotBeNull();
        again!.LeaseUntil.Should().Be(T0.AddHours(4));
    }

    [Fact]
    public async Task TryClaimAsync_SeenUnderNewSource_KeepsNameUpdatesSource()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));
        await Store.ReleaseAsync("abc123", T0);

        var again = await Store.TryClaimAsync(Recording with { SourceId = "content://b", DisplayName = "Copy.mp3" }, T0.AddMinutes(1), T0.AddHours(2));

        again!.SourceId.Should().Be("content://b");
        again.DisplayName.Should().Be("Team sync.mp3");
        again.CreatedAt.Should().Be(T0);
    }

    [Fact]
    public async Task TryClaimAsync_Concurrent_OnlyOneWins()
    {
        var claims = Enumerable.Range(0, 20)
            .Select(_ => Task.Run(async () => await Store.TryClaimAsync(Recording, T0, T0.AddHours(2))))
            .ToArray();

        var results = await Task.WhenAll(claims);

        results.Count(r => r is not null).Should().Be(1);
        (await Store.ListAsync()).Should().HaveCount(1);
    }

    [Fact]
    public async Task SaveTranscriptAndSummary_StoresTextAndAdvancesStatus()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        await Store.SaveTranscriptAsync("abc123", "We met.", T0.AddMinutes(1));
        var transcribed = await Store.FindAsync("abc123");
        await Store.SaveSummaryAsync("abc123", "# Minutes", T0.AddMinutes(2));
        var summarized = await Store.FindAsync("abc123");

        transcribed!.Status.Should().Be(ProcessingStatus.Transcribed);
        transcribed.Transcript.Should().Be("We met.");
        summarized!.Status.Should().Be(ProcessingStatus.Summarized);
        summarized.Summary.Should().Be("# Minutes");
        summarized.UpdatedAt.Should().Be(T0.AddMinutes(2));
    }

    [Fact]
    public async Task MarkFailedAsync_RecordsErrorAndReleasesLease()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        await Store.MarkFailedAsync("abc123", Error.Transient("service.network", "offline"), 1, T0.AddMinutes(1), T0);

        var record = await Store.FindAsync("abc123");
        record!.Status.Should().Be(ProcessingStatus.Failed);
        record.AttemptCount.Should().Be(1);
        record.NextAttemptAt.Should().Be(T0.AddMinutes(1));
        record.LastError.Should().Be(Error.Transient("service.network", "offline"));
        record.LeaseUntil.Should().BeNull();
        record.NeedsAttention.Should().BeFalse();
    }

    [Fact]
    public async Task MarkFailedAsync_NoRetry_NeedsAttention()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        await Store.MarkFailedAsync("abc123", Error.Permanent("service.unauthorized", "bad key"), 1, null, T0);

        var record = await Store.FindAsync("abc123");
        record!.NextAttemptAt.Should().BeNull();
        record.LastError!.IsTransient.Should().BeFalse();
        record.NeedsAttention.Should().BeTrue();
    }

    [Fact]
    public async Task MarkCompletedAsync_ClearsIntermediateTextErrorAndLease()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));
        await Store.SaveTranscriptAsync("abc123", "We met.", T0);
        await Store.SaveSummaryAsync("abc123", "# Minutes", T0);
        await Store.MarkFailedAsync("abc123", Error.Transient("x", "y"), 1, T0, T0);
        await Store.TryClaimAsync(Recording, T0.AddMinutes(1), T0.AddHours(2));

        await Store.MarkCompletedAsync("abc123", "Vault/2026-12-28 0900 Team sync.md", T0.AddMinutes(5));

        var record = await Store.FindAsync("abc123");
        record!.Status.Should().Be(ProcessingStatus.Completed);
        record.OutputLocation.Should().Be("Vault/2026-12-28 0900 Team sync.md");
        record.CompletedAt.Should().Be(T0.AddMinutes(5));
        record.Transcript.Should().BeNull();
        record.Summary.Should().BeNull();
        record.LastError.Should().BeNull();
        record.NextAttemptAt.Should().BeNull();
        record.LeaseUntil.Should().BeNull();
        record.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task ListDueForRetryAsync_ReturnsOnlyDueUnleasedFailures()
    {
        await AddFailedAsync("due-early", T0.AddMinutes(-10));
        await AddFailedAsync("due-late", T0.AddMinutes(-1));
        await AddFailedAsync("not-yet", T0.AddMinutes(10));
        await AddFailedAsync("permanent", null);
        await AddFailedAsync("leased", T0.AddMinutes(-5));
        await Store.TryClaimAsync(new NewRecording("leased", "s", "n", 1), T0, T0.AddHours(1));
        await Store.TryClaimAsync(new NewRecording("pending", "s", "n", 1), T0, T0.AddHours(-1));

        var due = await Store.ListDueForRetryAsync(T0);

        due.Select(r => r.Fingerprint).Should().Equal("due-early", "due-late");
    }

    [Fact]
    public async Task ListAsync_NewestFirst()
    {
        await Store.TryClaimAsync(new NewRecording("old", "s", "n", 1), T0, T0);
        await Store.TryClaimAsync(new NewRecording("new", "s", "n", 1), T0.AddMinutes(1), T0);

        var all = await Store.ListAsync();

        all.Select(r => r.Fingerprint).Should().Equal("new", "old");
    }

    [Fact]
    public async Task ReleaseAllLeasesAsync_ClearsEveryLease()
    {
        await Store.TryClaimAsync(new NewRecording("one", "s", "n", 1), T0, T0.AddHours(2));
        await Store.TryClaimAsync(new NewRecording("two", "s", "n", 1), T0, T0.AddHours(2));

        await Store.ReleaseAllLeasesAsync(T0.AddMinutes(1));

        (await Store.ListAsync()).Should().OnlyContain(r => r.LeaseUntil == null);
        (await Store.TryClaimAsync(new NewRecording("one", "s", "n", 1), T0.AddMinutes(1), T0.AddHours(2))).Should().NotBeNull();
    }

    [Fact]
    public async Task FindAsync_Unknown_ReturnsNull()
    {
        (await Store.FindAsync("nope")).Should().BeNull();
    }

    [Fact]
    public async Task OpenAsync_ExistingDatabase_KeepsData()
    {
        await Store.TryClaimAsync(Recording, T0, T0.AddHours(2));

        var reopened = await SqliteProcessingStore.OpenAsync(_database.Path);

        (await reopened.FindAsync("abc123")).Should().NotBeNull();
    }

    [Fact]
    public async Task OpenAsync_NewerSchema_Refuses()
    {
        await using (var connection = new SqliteConnection($"Data Source={_database.Path}"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99";
            await command.ExecuteNonQueryAsync();
        }

        var open = async () => await SqliteProcessingStore.OpenAsync(_database.Path);

        await open.Should().ThrowAsync<InvalidOperationException>().WithMessage("*newer version*");
    }

    private async Task AddFailedAsync(string fingerprint, DateTimeOffset? nextAttemptAt)
    {
        await Store.TryClaimAsync(new NewRecording(fingerprint, "s", "n", 1), T0.AddHours(-1), T0.AddHours(-1));
        await Store.MarkFailedAsync(fingerprint, Error.Transient("x", "y"), 1, nextAttemptAt, T0.AddHours(-1));
    }
}
