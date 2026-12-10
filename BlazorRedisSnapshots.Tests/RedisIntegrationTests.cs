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
        var legacyId = Guid.NewGuid();
        var legacyKey = "blazor-redis-snapshots:v1:" + legacyId.ToString("N");
        const string legacyIndex = "blazor-redis-snapshots:v1:index";
        var legacyJson = System.Text.Json.JsonSerializer.Serialize(new
        {
            schemaVersion = 1, id = legacyId, name = "Earlier demo",
            savedAt = DateTimeOffset.UtcNow, expiresAt = DateTimeOffset.UtcNow.AddMinutes(30),
            componentName = "workpad",
            state = new { title = "Earlier state", notes = "", priority = "Normal", dueDate = (DateOnly?)null, items = Array.Empty<object>() }
        });
        try
        {
            await database.StringSetAsync(legacyKey, legacyJson, TimeSpan.FromMinutes(30));
            await database.SortedSetAddAsync(legacyIndex, legacyId.ToString("N"), DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeMilliseconds());
            Assert.IsNull(await store.RestoreAsync(legacyId));
            var onboarding = new EmployeeOnboardingDto("Fictional New Starter", "People", new(2027, 1, 10), "First-day notes",
                [new(Guid.NewGuid(), "First", true), new(Guid.NewGuid(), "Second", false)]);
            var state = SnapshotJson.Capture(onboarding);
            var profile = new EmployeeProfileDto("Sample Employee", "Engineer", "Engineering", "Remote",
                "Sample Manager", new(2027, 2, 1), "Profile notes", true);
            var first = await store.SaveAsync("First snapshot", "employee-onboarding", state);
            ids.Add(first.Id);
            var second = await store.SaveAsync("Second snapshot", "employee-profile", SnapshotJson.Capture(profile));
            ids.Add(second.Id);
            var restored = await store.RestoreAsync(first.Id);
            Assert.IsNotNull(restored);
            Assert.AreEqual("employee-onboarding", restored.ComponentName);
            var restoredOnboarding = SnapshotJson.ReadState<EmployeeOnboardingDto>(restored.State);
            Assert.AreEqual("Fictional New Starter", restoredOnboarding.EmployeeName);
            Assert.AreEqual("First-day notes", restoredOnboarding.Notes);
            Assert.AreEqual("People", restoredOnboarding.Department);
            Assert.AreEqual(onboarding.StartDate, restoredOnboarding.StartDate);
            CollectionAssert.AreEqual(onboarding.Tasks, restoredOnboarding.Tasks);
            var restoredProfile = await store.RestoreAsync(second.Id);
            Assert.IsNotNull(restoredProfile);
            Assert.AreEqual("employee-profile", restoredProfile.ComponentName);
            Assert.AreEqual(profile, SnapshotJson.ReadState<EmployeeProfileDto>(restoredProfile.State));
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

            var corrupt = await store.SaveAsync("Corrupt example", "employee-onboarding", state);
            ids.Add(corrupt.Id);
            await database.StringSetAsync(RedisSnapshotStore.KeyPrefix + corrupt.Id.ToString("N"), "{");
            await Assert.ThrowsExactlyAsync<SnapshotDataException>(() => store.RestoreAsync(corrupt.Id));
            await Assert.ThrowsExactlyAsync<SnapshotDataException>(() => store.ListAsync());
            await store.DeleteAsync(corrupt.Id);

            var search = new EmployeeDirectoryDto(new("Mina", "Engineering"), new("engineer", "Engineering"), "search", null);
            var detail = search with { Stage = "detail", SelectedEmployeeId = "EMP-1002" };
            foreach (var directoryState in new[] { search, detail })
            {
                var saved = await store.SaveAsync($"Directory {directoryState.Stage}", "employee-directory",
                    SnapshotJson.Capture(directoryState));
                ids.Add(saved.Id);
                var restoredDirectory = await store.RestoreAsync(saved.Id);
                Assert.IsNotNull(restoredDirectory);
                Assert.AreEqual("employee-directory", restoredDirectory.ComponentName);
                Assert.AreEqual(directoryState, SnapshotJson.ReadState<EmployeeDirectoryDto>(restoredDirectory.State));
                await store.DeleteAsync(saved.Id);
            }

            var boundedIds = new List<Guid>();
            for (var i = 0; i <= RedisSnapshotStore.Capacity; i++)
            {
                var saved = await store.SaveAsync($"Capacity example {i}", "employee-onboarding", state);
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
            Assert.AreEqual(legacyJson, (string?)await database.StringGetAsync(legacyKey));
            Assert.IsNotNull(await database.SortedSetScoreAsync(legacyIndex, legacyId.ToString("N")));
        }
        finally
        {
            foreach (var id in ids)
                await store.DeleteAsync(id);
            await database.KeyDeleteAsync(legacyKey);
            await database.SortedSetRemoveAsync(legacyIndex, legacyId.ToString("N"));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
