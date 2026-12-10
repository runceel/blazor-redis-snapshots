using System.Text.Json;
using BlazorRedisSnapshots.Web.Components.Editors;
using BlazorRedisSnapshots.Web.Employees;
using Microsoft.AspNetCore.Components;

namespace BlazorRedisSnapshots.Web.Snapshots;

public sealed record EditorDefinition(string Name, string Label, string TabLabel, string Route, Type ComponentType);

public sealed record EditorSession(
    string ComponentName, Type ComponentType,
    IDictionary<string, object> Parameters, Func<JsonElement> CaptureState);

public static class EditorRegistry
{
    public static IReadOnlyList<EditorDefinition> Definitions { get; } =
    [
        new("employee-directory", "Employee directory", "Employees", "/employees", typeof(EmployeeDirectoryView)),
        new("employee-profile", "Employee profile", "Profile", "/profile", typeof(EmployeeProfileEditor)),
        new("employee-onboarding", "Employee onboarding", "Onboarding", "/onboarding", typeof(EmployeeOnboardingEditor))
    ];

    public static EditorDefinition Resolve(string name) =>
        Definitions.FirstOrDefault(definition => definition.Name == name)
        ?? throw new SnapshotDataException("This workspace names an unsupported screen or earlier demo type.");

    public static string RouteFor(SnapshotDto snapshot)
    {
        SnapshotJson.Validate(snapshot);
        if (snapshot.ComponentName == "employee-directory")
        {
            var state = SnapshotJson.ReadState<EmployeeDirectoryDto>(snapshot.State);
            return state.Stage == "detail"
                ? "/employees/" + Uri.EscapeDataString(state.SelectedEmployeeId!)
                : "/employees";
        }
        return Resolve(snapshot.ComponentName).Route;
    }

    public static string RestoredPageUrl(SnapshotDto snapshot) =>
        $"{RouteFor(snapshot)}?snapshot={snapshot.Id:N}&restore={Guid.NewGuid():N}";

    public static EditorSession Create(string name, object receiver) => name switch
    {
        "employee-directory" => DirectorySession(new(new("", "All"), null, "search", null), receiver),
        "employee-profile" => ProfileSession(new("", "", "Engineering", "", "", null, "", false), receiver),
        "employee-onboarding" => OnboardingSession(new("", "Engineering", null, "", []), receiver),
        _ => throw new SnapshotDataException("The selected employee screen is not allowed.")
    };

    public static EditorSession Restore(SnapshotDto snapshot, object receiver)
    {
        SnapshotJson.Validate(snapshot);
        return snapshot.ComponentName switch
        {
            "employee-directory" => DirectorySession(SnapshotJson.ReadState<EmployeeDirectoryDto>(snapshot.State), receiver),
            "employee-profile" => ProfileSession(SnapshotJson.ReadState<EmployeeProfileDto>(snapshot.State), receiver),
            "employee-onboarding" => OnboardingSession(SnapshotJson.ReadState<EmployeeOnboardingDto>(snapshot.State), receiver),
            _ => throw new SnapshotDataException("The saved employee screen is not allowed.")
        };
    }

    public static void ValidateState(string componentName, JsonElement state)
    {
        _ = Resolve(componentName);
        switch (componentName)
        {
            case "employee-directory":
                EmployeeData.Validate(SnapshotJson.ReadState<EmployeeDirectoryDto>(state));
                break;
            case "employee-profile":
                var profile = SnapshotJson.ReadState<EmployeeProfileDto>(state);
                if (profile.FullName is null || profile.FullName.Length > 120 ||
                    profile.JobTitle is null || profile.JobTitle.Length > 120 ||
                    !EmployeeData.Departments.Contains(profile.Department) ||
                    profile.Location is null || profile.Location.Length > 120 ||
                    profile.Manager is null || profile.Manager.Length > 120 ||
                    profile.Notes is null || profile.Notes.Length > 4000)
                    throw new SnapshotDataException("The saved employee profile values are invalid.");
                break;
            case "employee-onboarding":
                var onboarding = SnapshotJson.ReadState<EmployeeOnboardingDto>(state);
                if (onboarding.EmployeeName is null || onboarding.EmployeeName.Length > 120 ||
                    !EmployeeData.Departments.Contains(onboarding.Department) ||
                    onboarding.Notes is null || onboarding.Notes.Length > 4000 ||
                    onboarding.Tasks is null || onboarding.Tasks.Count > 20 ||
                    onboarding.Tasks.Any(task => task is null || task.Id == Guid.Empty ||
                        task.Title is null || task.Title.Length > 200) ||
                    onboarding.Tasks.Select(task => task.Id).Distinct().Count() != onboarding.Tasks.Count)
                    throw new SnapshotDataException("The saved onboarding values are invalid.");
                break;
        }
    }

    private static EditorSession DirectorySession(EmployeeDirectoryDto initial, object receiver)
    {
        var state = initial;
        var parameters = new Dictionary<string, object> { [nameof(EmployeeDirectoryView.State)] = state };
        parameters[nameof(EmployeeDirectoryView.StateChanged)] = EventCallback.Factory.Create<EmployeeDirectoryDto>(
            receiver, value =>
            {
                state = value;
                parameters[nameof(EmployeeDirectoryView.State)] = state;
            });
        return new("employee-directory", typeof(EmployeeDirectoryView), parameters, () => SnapshotJson.Capture(state));
    }

    private static EditorSession ProfileSession(EmployeeProfileDto initial, object receiver)
    {
        var state = initial;
        var parameters = new Dictionary<string, object> { [nameof(EmployeeProfileEditor.State)] = state };
        parameters[nameof(EmployeeProfileEditor.StateChanged)] = EventCallback.Factory.Create<EmployeeProfileDto>(
            receiver, value =>
            {
                state = value;
                parameters[nameof(EmployeeProfileEditor.State)] = state;
            });
        return new("employee-profile", typeof(EmployeeProfileEditor), parameters, () => SnapshotJson.Capture(state));
    }

    private static EditorSession OnboardingSession(EmployeeOnboardingDto initial, object receiver)
    {
        var state = initial;
        var parameters = new Dictionary<string, object> { [nameof(EmployeeOnboardingEditor.State)] = state };
        parameters[nameof(EmployeeOnboardingEditor.StateChanged)] = EventCallback.Factory.Create<EmployeeOnboardingDto>(
            receiver, value =>
            {
                state = value;
                parameters[nameof(EmployeeOnboardingEditor.State)] = state;
            });
        return new("employee-onboarding", typeof(EmployeeOnboardingEditor), parameters, () => SnapshotJson.Capture(state));
    }
}
