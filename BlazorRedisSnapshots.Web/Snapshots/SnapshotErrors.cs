using StackExchange.Redis;

namespace BlazorRedisSnapshots.Web.Snapshots;

public static class SnapshotErrors
{
    public const string Unavailable = "This workspace is unavailable: it expired, was deleted, or belongs to an earlier demo version. Nothing was restored.";

    public static bool IsExpected(Exception ex) =>
        ex is RedisException or SnapshotDataException;

    public static string Message(Exception ex) => ex switch
    {
        SnapshotDataException data => $"Invalid snapshot data: {data.Message} Nothing was restored or saved. Remove invalid entries from Redis before trying again.",
        _ => "Redis is unavailable or the operation failed. A save/delete outcome may be unknown; refresh the list before retrying. No restore was applied."
    };
}
