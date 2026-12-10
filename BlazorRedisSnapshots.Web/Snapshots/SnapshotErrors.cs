using StackExchange.Redis;

namespace BlazorRedisSnapshots.Web.Snapshots;

public static class SnapshotErrors
{
    public static bool IsExpected(Exception ex) =>
        ex is RedisException or SnapshotDataException;

    public static string Message(Exception ex) => ex switch
    {
        SnapshotDataException => "Invalid snapshot data. Nothing was restored or saved. Delete invalid entries from Redis before trying again.",
        _ => "Redis is unavailable or the operation failed. A save/delete outcome may be unknown; refresh the list before retrying. No restore was applied."
    };
}
