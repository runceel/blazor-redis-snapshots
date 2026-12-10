using System.Text.Json;

namespace BlazorRedisSnapshots.Web.Snapshots;

// Only values cross the persistence boundary: no components, circuits or services.
public sealed record WorkItemDto(Guid Id, string Text, bool IsDone);

public sealed record WorkpadDto(
    string Title, string Notes, string Priority, DateOnly? DueDate, List<WorkItemDto> Items);

public sealed record SnapshotDto(
    int Version, Guid Id, string Name, DateTimeOffset SavedAt,
    DateTimeOffset ExpiresAt, WorkpadDto State);

public sealed class SnapshotDataException(string message, Exception? inner = null)
    : Exception(message, inner);

public static class SnapshotJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(SnapshotDto snapshot)
    {
        Validate(snapshot);
        return JsonSerializer.Serialize(snapshot, Options);
    }

    public static SnapshotDto Deserialize(string json, Guid expectedId)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize<SnapshotDto>(json, Options)
                ?? throw new SnapshotDataException("The saved snapshot is empty.");
            Validate(snapshot);
            if (snapshot.Id != expectedId)
                throw new SnapshotDataException("The snapshot ID does not match its Redis key.");
            return snapshot;
        }
        catch (JsonException ex)
        {
            throw new SnapshotDataException("The saved JSON cannot be read.", ex);
        }
    }

    public static void Validate(SnapshotDto snapshot)
    {
        if (snapshot.Version != 1 || snapshot.Id == Guid.Empty ||
            string.IsNullOrWhiteSpace(snapshot.Name) || snapshot.Name.Length > 80 ||
            snapshot.SavedAt == default || snapshot.ExpiresAt <= snapshot.SavedAt)
            throw new SnapshotDataException("The snapshot metadata or version is invalid.");

        var state = snapshot.State;
        if (state is null || state.Title is null || state.Title.Length > 120 ||
            state.Notes is null || state.Notes.Length > 4000 ||
            state.Priority is not ("Normal" or "High" or "Low") ||
            state.Items is null || state.Items.Count > 20 ||
            state.Items.Any(item => item is null || item.Id == Guid.Empty ||
                item.Text is null || item.Text.Length > 200) ||
            state.Items.Select(item => item.Id).Distinct().Count() != state.Items.Count)
            throw new SnapshotDataException("The saved editor values are invalid.");
    }
}
