using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlazorRedisSnapshots.Web.Snapshots;

// Only values cross the persistence boundary: no components, circuits or services.
public sealed record WorkItemDto(Guid Id, string Text, bool IsDone);

public sealed record WorkpadDto(
    string Title, string Notes, string Priority, DateOnly? DueDate, List<WorkItemDto> Items);

public sealed record NoteCardDto(string Heading, string Body, string Theme, bool IsPinned);

public sealed record CatalogCriteriaDto(string Keyword, string Category);

public sealed record CatalogBrowserDto(
    CatalogCriteriaDto Draft, CatalogCriteriaDto? Applied, string Stage, string? SelectedItemId);

public sealed record SnapshotDto(
    int SchemaVersion, Guid Id, string Name, DateTimeOffset SavedAt,
    DateTimeOffset ExpiresAt, string ComponentName, JsonElement State);

public sealed class SnapshotDataException(string message, Exception? inner = null)
    : Exception(message, inner);

public static class SnapshotJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static JsonElement Capture<T>(T dto) => JsonSerializer.SerializeToElement(dto, Options);

    public static T ReadState<T>(JsonElement state) where T : class
    {
        try
        {
            return state.Deserialize<T>(Options)
                ?? throw new SnapshotDataException("The saved editor state is empty.");
        }
        catch (JsonException ex)
        {
            throw new SnapshotDataException("The saved state does not match the component DTO.", ex);
        }
    }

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
        if (snapshot.SchemaVersion != 1 || snapshot.Id == Guid.Empty ||
            string.IsNullOrWhiteSpace(snapshot.Name) || snapshot.Name.Length > 80 ||
            snapshot.SavedAt == default || snapshot.ExpiresAt <= snapshot.SavedAt ||
            snapshot.State.ValueKind != JsonValueKind.Object)
            throw new SnapshotDataException("The snapshot metadata or version is invalid.");

        EditorRegistry.ValidateState(snapshot.ComponentName, snapshot.State);
    }
}
