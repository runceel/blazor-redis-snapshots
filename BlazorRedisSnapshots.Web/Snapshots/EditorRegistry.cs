using System.Text.Json;
using BlazorRedisSnapshots.Web.Components.Editors;

namespace BlazorRedisSnapshots.Web.Snapshots;

public sealed record EditorDefinition(string Name, string Label, Type ComponentType);

public sealed record EditorSession(
    string ComponentName, Type ComponentType,
    IDictionary<string, object> Parameters, Func<JsonElement> CaptureState);

public static class EditorRegistry
{
    public static IReadOnlyList<EditorDefinition> Definitions { get; } =
    [
        new("workpad", "Workpad checklist", typeof(WorkpadForm)),
        new("note-card", "Note card", typeof(NoteCardForm))
    ];

    public static EditorDefinition Resolve(string name) =>
        Definitions.FirstOrDefault(definition => definition.Name == name)
        ?? throw new SnapshotDataException("The snapshot names an unknown component.");

    public static EditorSession Create(string name) => name switch
    {
        "workpad" => WorkpadSession(new()),
        "note-card" => NoteCardSession(new()),
        _ => throw new SnapshotDataException("The selected component is not allowed.")
    };

    public static EditorSession Restore(SnapshotDto snapshot)
    {
        SnapshotJson.Validate(snapshot);
        return snapshot.ComponentName switch
        {
            "workpad" => WorkpadSession(WorkpadEditor.FromDto(SnapshotJson.ReadState<WorkpadDto>(snapshot.State))),
            "note-card" => NoteCardSession(NoteCardEditor.FromDto(SnapshotJson.ReadState<NoteCardDto>(snapshot.State))),
            _ => throw new SnapshotDataException("The saved component is not allowed.")
        };
    }

    public static void ValidateState(string componentName, JsonElement state)
    {
        _ = Resolve(componentName);
        switch (componentName)
        {
            case "workpad":
                var workpad = SnapshotJson.ReadState<WorkpadDto>(state);
                if (workpad.Title is null || workpad.Title.Length > 120 ||
                    workpad.Notes is null || workpad.Notes.Length > 4000 ||
                    workpad.Priority is not ("Normal" or "High" or "Low") ||
                    workpad.Items is null || workpad.Items.Count > 20 ||
                    workpad.Items.Any(item => item is null || item.Id == Guid.Empty ||
                        item.Text is null || item.Text.Length > 200) ||
                    workpad.Items.Select(item => item.Id).Distinct().Count() != workpad.Items.Count)
                    throw new SnapshotDataException("The saved checklist values are invalid.");
                break;
            case "note-card":
                var note = SnapshotJson.ReadState<NoteCardDto>(state);
                if (note.Heading is null || note.Heading.Length > 120 ||
                    note.Body is null || note.Body.Length > 6000 ||
                    note.Theme is not ("Sand" or "Mint" or "Lilac"))
                    throw new SnapshotDataException("The saved note card values are invalid.");
                break;
        }
    }

    private static EditorSession WorkpadSession(WorkpadEditor model) => new(
        "workpad", typeof(WorkpadForm),
        new Dictionary<string, object> { [nameof(WorkpadForm.Model)] = model },
        () => SnapshotJson.Capture(model.ToDto()));

    private static EditorSession NoteCardSession(NoteCardEditor model) => new(
        "note-card", typeof(NoteCardForm),
        new Dictionary<string, object> { [nameof(NoteCardForm.Model)] = model },
        () => SnapshotJson.Capture(model.ToDto()));
}
