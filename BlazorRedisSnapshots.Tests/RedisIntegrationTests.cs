using BlazorRedisSnapshots.Web.Snapshots;
using StackExchange.Redis;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
[TestCategory("Redis")]
public sealed class RedisIntegrationTests
{
    [TestMethod]
    public async Task Store_RealRedis_RoundTripsAllTypesAndHandlesExpiryCorruptionAndCapacity()
    {
        var connectionString = Environment.GetEnvironmentVariable("SNAPSHOT_TEST_REDIS");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Inconclusive("Set SNAPSHOT_TEST_REDIS to the Aspire-managed demo Redis connection string.");

        // A separate logical database prevents tests from changing the editor's snapshots.
        var configuration = ConfigurationOptions.Parse(connectionString);
        configuration.DefaultDatabase = 15;
        using var connection = await ConnectionMultiplexer.ConnectAsync(configuration);
        var database = connection.GetDatabase();
        var store = new RedisSnapshotStore(connection, TimeProvider.System);
        var ids = new List<Guid>();
        try
        {
            var workpad = new WorkpadDto("Original", "Notes", "High", new(2026, 12, 20),
                [new(Guid.NewGuid(), "First", true), new(Guid.NewGuid(), "Second", false)]);
            var state = SnapshotJson.Capture(workpad);
            var note = new NoteCardDto("A note", "Its own state", "Mint", true);
            var first = await store.SaveAsync("First snapshot", "workpad", state);
            ids.Add(first.Id);
            var second = await store.SaveAsync("Second snapshot", "note-card", SnapshotJson.Capture(note));
            ids.Add(second.Id);
            var restored = await store.RestoreAsync(first.Id);
            Assert.IsNotNull(restored);
            Assert.AreEqual("workpad", restored.ComponentName);
            var restoredWorkpad = SnapshotJson.ReadState<WorkpadDto>(restored.State);
            Assert.AreEqual("Original", restoredWorkpad.Title);
            Assert.AreEqual("Notes", restoredWorkpad.Notes);
            Assert.AreEqual("High", restoredWorkpad.Priority);
            Assert.AreEqual(workpad.DueDate, restoredWorkpad.DueDate);
            CollectionAssert.AreEqual(workpad.Items, restoredWorkpad.Items);
            var restoredNote = await store.RestoreAsync(second.Id);
            Assert.IsNotNull(restoredNote);
            Assert.AreEqual("note-card", restoredNote.ComponentName);
            Assert.AreEqual(note, SnapshotJson.ReadState<NoteCardDto>(restoredNote.State));
            Assert.HasCount(2, await store.ListAsync());
            var ttl = await database.KeyTimeToLiveAsync(RedisSnapshotStore.KeyPrefix + first.Id.ToString("N"));
            Assert.IsNotNull(ttl);
            Assert.IsInRange(TimeSpan.FromMinutes(29), RedisSnapshotStore.Retention, ttl.Value);

            await store.DeleteAsync(second.Id);
            Assert.IsNull(await store.RestoreAsync(second.Id));
            Assert.HasCount(1, await store.ListAsync());

            var firstKey = RedisSnapshotStore.KeyPrefix + first.Id.ToString("N");
            await database.KeyExpireAsync(firstKey, TimeSpan.FromMilliseconds(1));
            await Task.Delay(30);
            Assert.IsNull(await store.RestoreAsync(first.Id));
            Assert.IsEmpty(await store.ListAsync());
            Assert.IsNull(await database.SortedSetScoreAsync(RedisSnapshotStore.IndexKey, first.Id.ToString("N")));

            var corrupt = await store.SaveAsync("Corrupt example", "workpad", state);
            ids.Add(corrupt.Id);
            await database.StringSetAsync(RedisSnapshotStore.KeyPrefix + corrupt.Id.ToString("N"), "{");
            await Assert.ThrowsExactlyAsync<SnapshotDataException>(() => store.RestoreAsync(corrupt.Id));
            await Assert.ThrowsExactlyAsync<SnapshotDataException>(() => store.ListAsync());
            await store.DeleteAsync(corrupt.Id);

            var search = new CatalogBrowserDto(new("journal", "Reading"), new("reading", "Reading"), "search", null);
            var detail = search with { Stage = "detail", SelectedItemId = "reading-journal" };
            foreach (var catalogState in new[] { search, detail })
            {
                var saved = await store.SaveAsync($"Catalog {catalogState.Stage}", "catalog-browser",
                    SnapshotJson.Capture(catalogState));
                ids.Add(saved.Id);
                var restoredCatalog = await store.RestoreAsync(saved.Id);
                Assert.IsNotNull(restoredCatalog);
                Assert.AreEqual("catalog-browser", restoredCatalog.ComponentName);
                Assert.AreEqual(catalogState, SnapshotJson.ReadState<CatalogBrowserDto>(restoredCatalog.State));
                await store.DeleteAsync(saved.Id);
            }

            var boundedIds = new List<Guid>();
            for (var i = 0; i <= RedisSnapshotStore.Capacity; i++)
            {
                var saved = await store.SaveAsync($"Capacity example {i}", "workpad", state);
                ids.Add(saved.Id);
                boundedIds.Add(saved.Id);
                await Task.Delay(2);
            }
            Assert.HasCount(RedisSnapshotStore.Capacity, await store.ListAsync());
            Assert.IsNull(await store.RestoreAsync(boundedIds[0]));
            Assert.IsNotNull(await store.RestoreAsync(boundedIds[^1]));

            var futureStore = new RedisSnapshotStore(connection,
                new FixedTimeProvider(DateTimeOffset.UtcNow.AddMinutes(31)));
            Assert.IsNull(await futureStore.RestoreAsync(boundedIds[^1]));
            Assert.IsEmpty(await futureStore.ListAsync());
        }
        finally
        {
            foreach (var id in ids)
                await store.DeleteAsync(id);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
