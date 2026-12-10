using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlazorRedisSnapshots.Web.Snapshots;

// Only values cross the persistence boundary: no components, circuits or services.
public sealed record OnboardingTaskDto(Guid Id, string Title, bool IsCompleted);

public sealed record EmployeeOnboardingDto(
    string EmployeeName, string Department, DateOnly? StartDate, string Notes, List<OnboardingTaskDto> Tasks);

public sealed record EmployeeProfileDto(
    string FullName, string JobTitle, string Department, string Location, string Manager,
    DateOnly? StartDate, string Notes, bool IsRemote);

public sealed record EmployeeSearchDto(string Keyword, string Department);

public sealed record EmployeeDirectoryDto(
    EmployeeSearchDto Draft, EmployeeSearchDto? Applied, string Stage, string? SelectedEmployeeId);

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
        if (snapshot.SchemaVersion != 2 || snapshot.Id == Guid.Empty ||
            string.IsNullOrWhiteSpace(snapshot.Name) || snapshot.Name.Length > 80 ||
            snapshot.SavedAt == default || snapshot.ExpiresAt <= snapshot.SavedAt ||
            snapshot.State.ValueKind != JsonValueKind.Object)
            throw new SnapshotDataException("The snapshot metadata or version is invalid.");

        EditorRegistry.ValidateState(snapshot.ComponentName, snapshot.State);
    }
}
