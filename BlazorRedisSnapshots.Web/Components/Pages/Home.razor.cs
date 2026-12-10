using BlazorRedisSnapshots.Web.Snapshots;
using Microsoft.AspNetCore.Components;

namespace BlazorRedisSnapshots.Web.Components.Pages;

public partial class Home
{
    [SupplyParameterFromQuery(Name = "snapshot")]
    public string? SnapshotId { get; set; }

    private EditorSession _session = default!;
    private Guid _componentKey = Guid.NewGuid();
    private string _snapshotName = "";
    private string? _error;
    private string? _status = "New blank editor. Nothing has been restored.";
    private bool _busy;
    private bool _loading;

    protected override void OnInitialized() => _session = EditorRegistry.Create("workpad", this);

    protected override async Task OnParametersSetAsync()
    {
        _error = null;
        if (SnapshotId is null)
            return;

        _loading = true;
        _status = null;
        try
        {
            if (!Guid.TryParseExact(SnapshotId, "N", out var id))
            {
                _error = "Invalid snapshot link. Nothing was restored.";
                return;
            }
            var snapshot = await Store.RestoreAsync(id);
            if (snapshot is null)
            {
                _error = "This snapshot has expired or was deleted. Nothing was restored.";
                return;
            }
            // Resolve only the allowlisted component and replace its instance after validation.
            _session = EditorRegistry.Restore(snapshot, this);
            _componentKey = Guid.NewGuid();
            _snapshotName = snapshot.Name;
            _status = $"Restored \"{snapshot.Name}\" ({EditorRegistry.Resolve(snapshot.ComponentName).Label}) saved at {snapshot.SavedAt.ToLocalTime():g}.";
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            Logger.LogWarning(ex, "Snapshot restore failed for {SnapshotId}", SnapshotId);
            _error = SnapshotErrors.Message(ex);
        }
        finally
        {
            _loading = false;
        }
    }

    private void SwitchEditor(ChangeEventArgs args)
    {
        try
        {
            ReplaceEditor(EditorRegistry.Create(args.Value?.ToString() ?? "", this));
        }
        catch (SnapshotDataException ex)
        {
            Logger.LogWarning(ex, "Editor selection was rejected");
            _error = SnapshotErrors.Message(ex);
        }
    }

    private void NewEditor() => ReplaceEditor(EditorRegistry.Create(_session.ComponentName, this));

    private void ReplaceEditor(EditorSession session)
    {
        _session = session;
        _componentKey = Guid.NewGuid();
        _snapshotName = "";
        _error = null;
        _status = $"New blank editor ({EditorRegistry.Resolve(session.ComponentName).Label}). Nothing has been restored.";
        Navigation.NavigateTo("/", replace: true);
    }

    private async Task Save()
    {
        _busy = true;
        _error = null;
        _status = null;
        try
        {
            var snapshot = await Store.SaveAsync(_snapshotName, _session.ComponentName, _session.CaptureState());
            _status = $"Saved \"{snapshot.Name}\" to Redis. Expires at {snapshot.ExpiresAt.ToLocalTime():t}.";
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            Logger.LogWarning(ex, "Snapshot save failed");
            _error = SnapshotErrors.Message(ex);
        }
        finally
        {
            _busy = false;
        }
    }
}
