using System.Text.Json;
using BlazorRedisSnapshots.Web.Snapshots;

namespace BlazorRedisSnapshots.Web.Employees;

// One instance per circuit. Inline snapshot previews never use this mutable page workspace.
public sealed class EmployeeWorkspaces
{
    public EmployeeDirectoryDto Directory { get; set; } = new(new("", "All"), null, "search", null);
    public EmployeeProfileDto Profile { get; set; } = new("", "", "Engineering", "", "", null, "", false);
    public EmployeeOnboardingDto Onboarding { get; set; } = new("", "Engineering", null, "", []);

    public JsonElement Capture(string componentName) => componentName switch
    {
        "employee-directory" => SnapshotJson.Capture(Directory),
        "employee-profile" => SnapshotJson.Capture(Profile),
        "employee-onboarding" => SnapshotJson.Capture(Onboarding),
        _ => throw new SnapshotDataException("This page is not an allowed employee workspace.")
    };

    public void Apply(SnapshotDto snapshot)
    {
        SnapshotJson.Validate(snapshot);
        switch (snapshot.ComponentName)
        {
            case "employee-directory": Directory = SnapshotJson.ReadState<EmployeeDirectoryDto>(snapshot.State); break;
            case "employee-profile": Profile = SnapshotJson.ReadState<EmployeeProfileDto>(snapshot.State); break;
            case "employee-onboarding": Onboarding = SnapshotJson.ReadState<EmployeeOnboardingDto>(snapshot.State); break;
            default: throw new SnapshotDataException("This page is not an allowed employee workspace.");
        }
    }

    public void Reset(string componentName)
    {
        switch (componentName)
        {
            case "employee-directory": Directory = new(new("", "All"), null, "search", null); break;
            case "employee-profile": Profile = new("", "", "Engineering", "", "", null, "", false); break;
            case "employee-onboarding": Onboarding = new("", "Engineering", null, "", []); break;
            default: throw new SnapshotDataException("This page is not an allowed employee workspace.");
        }
    }
}
