using System.Text.Json;
using BlazorRedisSnapshots.Web.Catalog;
using BlazorRedisSnapshots.Web.Components.Editors;
using Microsoft.AspNetCore.Components;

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
        new("note-card", "Note card", typeof(NoteCardForm)),
        new("catalog-browser", "Catalog search & detail", typeof(CatalogBrowserForm))
    ];

    public static EditorDefinition Resolve(string name) =>
        Definitions.FirstOrDefault(definition => definition.Name == name)
        ?? throw new SnapshotDataException("The snapshot names an unknown component.");

    public static EditorSession Create(string name, object receiver) => name switch
    {
        "workpad" => WorkpadSession(new("", "", "Normal", null, []), receiver),
        "note-card" => NoteCardSession(new("", "", "Sand", false), receiver),
        "catalog-browser" => CatalogSession(new(new("", "All"), null, "search", null), receiver),
        _ => throw new SnapshotDataException("The selected component is not allowed.")
    };

    public static EditorSession Restore(SnapshotDto snapshot, object receiver)
    {
        SnapshotJson.Validate(snapshot);
        return snapshot.ComponentName switch
        {
            "workpad" => WorkpadSession(SnapshotJson.ReadState<WorkpadDto>(snapshot.State), receiver),
            "note-card" => NoteCardSession(SnapshotJson.ReadState<NoteCardDto>(snapshot.State), receiver),
            "catalog-browser" => CatalogSession(SnapshotJson.ReadState<CatalogBrowserDto>(snapshot.State), receiver),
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
            case "catalog-browser":
                CatalogData.Validate(SnapshotJson.ReadState<CatalogBrowserDto>(state));
                break;
        }
    }

    private static EditorSession WorkpadSession(WorkpadDto initial, object receiver)
    {
        var state = initial;
        var parameters = new Dictionary<string, object> { [nameof(WorkpadForm.State)] = state };
        parameters[nameof(WorkpadForm.StateChanged)] = EventCallback.Factory.Create<WorkpadDto>(
            receiver, value =>
            {
                state = value;
                parameters[nameof(WorkpadForm.State)] = state;
            });
        return new("workpad", typeof(WorkpadForm), parameters, () => SnapshotJson.Capture(state));
    }

    private static EditorSession NoteCardSession(NoteCardDto initial, object receiver)
    {
        var state = initial;
        var parameters = new Dictionary<string, object> { [nameof(NoteCardForm.State)] = state };
        parameters[nameof(NoteCardForm.StateChanged)] = EventCallback.Factory.Create<NoteCardDto>(
            receiver, value =>
            {
                state = value;
                parameters[nameof(NoteCardForm.State)] = state;
            });
        return new("note-card", typeof(NoteCardForm), parameters, () => SnapshotJson.Capture(state));
    }

    private static EditorSession CatalogSession(CatalogBrowserDto initial, object receiver)
    {
        var state = initial;
        var parameters = new Dictionary<string, object> { [nameof(CatalogBrowserForm.State)] = state };
        parameters[nameof(CatalogBrowserForm.StateChanged)] = EventCallback.Factory.Create<CatalogBrowserDto>(
            receiver, value =>
            {
                state = value;
                parameters[nameof(CatalogBrowserForm.State)] = state;
            });
        return new("catalog-browser", typeof(CatalogBrowserForm), parameters, () => SnapshotJson.Capture(state));
    }
}
