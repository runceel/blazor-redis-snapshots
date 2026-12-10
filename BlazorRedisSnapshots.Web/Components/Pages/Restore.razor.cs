using BlazorRedisSnapshots.Web.Snapshots;
using Microsoft.AspNetCore.Components;

namespace BlazorRedisSnapshots.Web.Components.Pages;

public partial class Restore
{
    [SupplyParameterFromQuery(Name = "snapshot")] public string? SnapshotId { get; set; }
    private IReadOnlyList<SnapshotDto> _snapshots = [];
    private EditorSession? _inlineSession;
    private SnapshotDto? _inlineSnapshot;
    private Guid _inlineKey = Guid.NewGuid();
    private bool _busy;
    private string? _error;
    private string? _status;
    private string? _loadedQuery;
    private int _restoreVersion;

    protected override Task OnInitializedAsync() => Refresh();

    protected override async Task OnParametersSetAsync()
    {
        if (SnapshotId is null)
        {
            _loadedQuery = null;
            return;
        }
        if (_loadedQuery == SnapshotId)
            return;
        _loadedQuery = SnapshotId;
        if (Guid.TryParseExact(SnapshotId, "N", out var id) && id != Guid.Empty)
            await RestoreHere(id);
        else
        {
            _restoreVersion++;
            _busy = false;
            _inlineSession = null;
            _inlineSnapshot = null;
            _status = null;
            _error = "The snapshot link contains an invalid ID. Nothing was restored.";
            Logger.LogWarning("Invalid inline snapshot link rejected");
        }
    }

    private async Task Refresh()
    {
        _busy = true;
        _error = null;
        _status = null;
        _snapshots = [];
        try
        {
            _snapshots = await Store.ListAsync();
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            Logger.LogWarning(ex, "Snapshot listing failed");
            _error = SnapshotErrors.Message(ex);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RestoreHere(Guid id)
    {
        var version = ++_restoreVersion;
        _busy = true;
        _error = null;
        _status = null;
        _inlineSession = null;
        _inlineSnapshot = null;
        try
        {
            var snapshot = await Store.RestoreAsync(id)
                ?? throw new SnapshotDataException(SnapshotErrors.Unavailable);
            if (version != _restoreVersion)
                return;
            _inlineSession = EditorRegistry.Restore(snapshot, this);
            _inlineSnapshot = snapshot;
            _inlineKey = Guid.NewGuid();
            _status = $"Restored \"{snapshot.Name}\" here as an independent DynamicComponent.";
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            Logger.LogWarning(ex, "Inline snapshot restore failed for {SnapshotId}", id);
            if (version == _restoreVersion)
                _error = SnapshotErrors.Message(ex);
        }
        finally
        {
            if (version == _restoreVersion)
                _busy = false;
        }
    }

    private async Task Delete(Guid id)
    {
        _busy = true;
        _error = null;
        _status = null;
        try
        {
            await Store.DeleteAsync(id);
            _snapshots = _snapshots.Where(snapshot => snapshot.Id != id).ToList();
            _status = "Snapshot deleted (or already expired).";
        }
        catch (Exception ex) when (SnapshotErrors.IsExpected(ex))
        {
            Logger.LogWarning(ex, "Snapshot deletion failed for {SnapshotId}", id);
            _error = SnapshotErrors.Message(ex);
        }
        finally
        {
            _busy = false;
        }
    }
}
