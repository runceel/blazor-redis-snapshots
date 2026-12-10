using BlazorRedisSnapshots.Web.Employees;
using BlazorRedisSnapshots.Web.Snapshots;
using Microsoft.AspNetCore.Components;

namespace BlazorRedisSnapshots.Web.Components.Pages;

public abstract class WorkspacePageBase : ComponentBase, IAsyncDisposable
{
    [Inject] protected EmployeeWorkspaces Workspaces { get; set; } = default!;
    [Inject] protected RedisSnapshotStore Store { get; set; } = default!;
    [Inject] protected NavigationManager Navigation { get; set; } = default!;
    [Inject] protected ILogger<WorkspacePageBase> Logger { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "snapshot")] public string? SnapshotId { get; set; }
    [SupplyParameterFromQuery(Name = "restore")] public string? RestoreRequest { get; set; }
    protected abstract string ComponentName { get; }
    protected Guid Revision { get; private set; } = Guid.NewGuid();
    protected string InitialName { get; private set; } = "";
    protected string? Error { get; private set; }
    protected string? Status { get; private set; }
    protected bool Loading { get; private set; }
    protected bool Saving { get; private set; }
    protected bool Unavailable { get; private set; }
    private string? _loadedRequest;

    protected override async Task OnParametersSetAsync()
    {
        var path = new Uri(Navigation.Uri).AbsolutePath;
        var request = $"{path}|{SnapshotId}|{RestoreRequest}";
        if (SnapshotId is not null && _loadedRequest == request)
            return;

        Error = null;
        Status = null;
        Unavailable = false;
        Loading = SnapshotId is not null;
        _loadedRequest = request;
        try
        {
            if (SnapshotId is not null)
            {
                if (!Guid.TryParseExact(SnapshotId, "N", out var id) || id == Guid.Empty)
                    throw new SnapshotDataException("The snapshot link contains an invalid ID.");
                var snapshot = await Store.RestoreAsync(id);
                if (_loadedRequest != request)
                    return;
                if (snapshot is null)
                    throw new SnapshotDataException(SnapshotErrors.Unavailable);
                if (snapshot.ComponentName != ComponentName || EditorRegistry.RouteFor(snapshot) != path)
                    throw new SnapshotDataException("The saved workspace does not match this page URL. Open it from Saved workspaces.");
                Workspaces.Apply(snapshot);
                InitialName = snapshot.Name;
                Revision = Guid.NewGuid();
                Status = $"Restored \"{snapshot.Name}\" on its employee page.";
            }
            else
            {
                InitialName = "";
            }
            ApplyRouteParameters();
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            if (_loadedRequest != request)
                return;
            Logger.LogWarning(ex, "Employee page restore or route was rejected");
            Error = ex is SnapshotDataException ? ex.Message : SnapshotErrors.Message(ex);
            Unavailable = true;
        }
        finally
        {
            if (_loadedRequest == request)
                Loading = false;
        }
    }

    protected virtual void ApplyRouteParameters() { }

    public ValueTask DisposeAsync()
    {
        // A Redis read that finishes after navigation must not replace another page's draft.
        _loadedRequest = null;
        return ValueTask.CompletedTask;
    }

    protected async Task Save(string name)
    {
        Saving = true;
        Error = null;
        Status = null;
        try
        {
            var snapshot = await Store.SaveAsync(name, ComponentName, Workspaces.Capture(ComponentName));
            Status = $"Saved \"{snapshot.Name}\" to Redis. Expires at {snapshot.ExpiresAt.ToLocalTime():t}.";
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            Logger.LogWarning(ex, "Employee workspace save failed");
            Error = SnapshotErrors.Message(ex);
        }
        finally
        {
            Saving = false;
        }
    }

    protected void NewWorkspace()
    {
        Workspaces.Reset(ComponentName);
        Revision = Guid.NewGuid();
        InitialName = "";
        Error = null;
        Status = "New workspace. No saved state was applied.";
        var route = EditorRegistry.Resolve(ComponentName).Route;
        if (new Uri(Navigation.Uri).AbsolutePath != route || SnapshotId is not null)
            Navigation.NavigateTo(route);
    }
}
