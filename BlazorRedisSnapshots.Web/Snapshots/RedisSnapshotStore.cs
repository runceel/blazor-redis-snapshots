using StackExchange.Redis;
using System.Text.Json;

namespace BlazorRedisSnapshots.Web.Snapshots;

public sealed class RedisSnapshotStore(IConnectionMultiplexer connection, TimeProvider timeProvider)
{
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(30);
    public const int Capacity = 50;
    public const string KeyPrefix = "blazor-redis-snapshots:v1:";
    public const string IndexKey = KeyPrefix + "index";

    // Payload, TTL and index update succeed together on the standalone demo Redis.
    private const string SaveScript = """
        redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
        redis.call('ZREMRANGEBYSCORE', KEYS[2], '-inf', ARGV[3])
        redis.call('ZADD', KEYS[2], ARGV[4], ARGV[5])
        local overflow = redis.call('ZREVRANGE', KEYS[2], ARGV[6], -1)
        for _, id in ipairs(overflow) do
            redis.call('DEL', ARGV[7] .. id)
            redis.call('ZREM', KEYS[2], id)
        end
        redis.call('PEXPIRE', KEYS[2], ARGV[2])
        return 1
        """;

    private const string ListScript = """
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', ARGV[1])
        local ids = redis.call('ZREVRANGE', KEYS[1], 0, ARGV[2])
        local result = {}
        for _, id in ipairs(ids) do
            local json = redis.call('GET', ARGV[3] .. id)
            if json then
                table.insert(result, id)
                table.insert(result, json)
            else
                redis.call('ZREM', KEYS[1], id)
            end
        end
        return result
        """;

    private IDatabase Database => connection.GetDatabase();

    public async Task<SnapshotDto> SaveAsync(string name, string componentName, JsonElement state)
    {
        var now = timeProvider.GetUtcNow();
        var snapshot = new SnapshotDto(1, Guid.NewGuid(), name.Trim(), now, now + Retention, componentName, state);
        var json = SnapshotJson.Serialize(snapshot);
        await Database.ScriptEvaluateAsync(SaveScript,
            [KeyPrefix + snapshot.Id.ToString("N"), IndexKey],
            [json, (long)Retention.TotalMilliseconds, now.ToUnixTimeMilliseconds(),
                snapshot.ExpiresAt.ToUnixTimeMilliseconds(), snapshot.Id.ToString("N"),
                Capacity, KeyPrefix]);
        return snapshot;
    }

    public async Task<IReadOnlyList<SnapshotDto>> ListAsync()
    {
        var now = timeProvider.GetUtcNow();
        var result = (RedisResult[])(await Database.ScriptEvaluateAsync(ListScript, [IndexKey],
            [now.ToUnixTimeMilliseconds(), Capacity - 1, KeyPrefix]))!;
        var snapshots = new List<SnapshotDto>();
        for (var i = 0; i < result.Length; i += 2)
        {
            if (!Guid.TryParseExact((string?)result[i], "N", out var id))
                throw new SnapshotDataException("The Redis snapshot index contains an invalid ID.");
            var snapshot = SnapshotJson.Deserialize((string)result[i + 1]!, id);
            if (snapshot.ExpiresAt > now)
                snapshots.Add(snapshot);
        }
        return snapshots;
    }

    public async Task<SnapshotDto?> RestoreAsync(Guid id)
    {
        var json = await Database.StringGetAsync(KeyPrefix + id.ToString("N"));
        if (json.IsNull)
            return null;
        var snapshot = SnapshotJson.Deserialize(json.ToString(), id);
        return snapshot.ExpiresAt > timeProvider.GetUtcNow() ? snapshot : null;
    }

    public async Task DeleteAsync(Guid id)
    {
        await Database.ScriptEvaluateAsync("""
            redis.call('DEL', KEYS[1])
            return redis.call('ZREM', KEYS[2], ARGV[1])
            """, [KeyPrefix + id.ToString("N"), IndexKey], [id.ToString("N")]);
    }
}
