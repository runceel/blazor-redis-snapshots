using BlazorRedisSnapshots.Web.Components.Editors;
using BlazorRedisSnapshots.Web.Employees;
using BlazorRedisSnapshots.Web.Snapshots;
using Microsoft.AspNetCore.Components;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
public sealed class SnapshotTests
{
    [TestMethod]
    public async Task OnboardingRoundTrip_RebuildsAllValuesAndCapturesLatestChildCallback()
    {
        var editor = new EmployeeOnboardingDto("Sample New Starter", "People", new(2027, 1, 10),
            "初日の予定\n機材の準備",
            [new(Guid.NewGuid(), "Prepare equipment", true), new(Guid.NewGuid(), "Team introduction", false)]);
        var snapshot = Envelope("employee-onboarding", SnapshotJson.Capture(editor));
        var json = SnapshotJson.Serialize(snapshot);
        editor.Tasks[0] = editor.Tasks[0] with { Title = "Changed" };
        editor.Tasks.RemoveAt(1);

        var session = EditorRegistry.Restore(SnapshotJson.Deserialize(json, snapshot.Id), new object());
        var restored = Assert.IsInstanceOfType<EmployeeOnboardingDto>(session.Parameters[nameof(EmployeeOnboardingEditor.State)]);
        Assert.AreEqual(typeof(EmployeeOnboardingEditor), session.ComponentType);
        Assert.AreEqual("Sample New Starter", restored.EmployeeName);
        Assert.AreEqual("People", restored.Department);
        Assert.AreEqual(new DateOnly(2027, 1, 10), restored.StartDate);
        Assert.AreEqual("初日の予定\n機材の準備", restored.Notes);
        Assert.HasCount(2, restored.Tasks);
        Assert.AreEqual("Prepare equipment", restored.Tasks[0].Title);
        Assert.IsTrue(restored.Tasks[0].IsCompleted);
        Assert.AreEqual("Team introduction", restored.Tasks[1].Title);
        Assert.IsFalse(restored.Tasks[1].IsCompleted);
        Assert.AreNotSame(editor.Tasks[0], restored.Tasks[0]);

        var callback = Assert.IsInstanceOfType<EventCallback<EmployeeOnboardingDto>>(
            session.Parameters[nameof(EmployeeOnboardingEditor.StateChanged)]);
        await callback.InvokeAsync(restored with
        {
            Notes = "子コンポーネントの最新入力",
            Tasks = [restored.Tasks[0] with { Title = "Updated child task", IsCompleted = false }]
        });
        var captured = SnapshotJson.ReadState<EmployeeOnboardingDto>(session.CaptureState());
        Assert.AreEqual("子コンポーネントの最新入力", captured.Notes);
        Assert.HasCount(1, captured.Tasks);
        Assert.AreEqual("Updated child task", captured.Tasks[0].Title);
        Assert.IsFalse(captured.Tasks[0].IsCompleted);
        var current = Assert.IsInstanceOfType<EmployeeOnboardingDto>(session.Parameters[nameof(EmployeeOnboardingEditor.State)]);
        CollectionAssert.AreEqual(captured.Tasks, current.Tasks);
    }

    [TestMethod]
    public async Task ProfileRoundTrip_RestoresBothChildrenAndCapturesTheirLatestValues()
    {
        var profile = new EmployeeProfileDto("Sample Employee", "Engineer", "Engineering", "Remote",
            "Sample Manager", new(2027, 2, 1), "First line\nSecond line", true);
        var snapshot = Envelope("employee-profile", SnapshotJson.Capture(profile));
        var restoredEnvelope = SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id);
        var session = EditorRegistry.Restore(restoredEnvelope, new object());
        var model = Assert.IsInstanceOfType<EmployeeProfileDto>(session.Parameters[nameof(EmployeeProfileEditor.State)]);
        Assert.AreEqual(typeof(EmployeeProfileEditor), session.ComponentType);
        Assert.AreEqual(profile, model);
        var callback = Assert.IsInstanceOfType<EventCallback<EmployeeProfileDto>>(
            session.Parameters[nameof(EmployeeProfileEditor.StateChanged)]);
        await callback.InvokeAsync(model with { FullName = "てすと", Notes = "Edited after restore", IsRemote = false });
        Assert.AreEqual(profile, SnapshotJson.ReadState<EmployeeProfileDto>(restoredEnvelope.State));
        var current = SnapshotJson.ReadState<EmployeeProfileDto>(session.CaptureState());
        Assert.AreEqual("てすと", current.FullName);
        Assert.AreEqual("Edited after restore", current.Notes);
        Assert.IsFalse(current.IsRemote);
    }

    [TestMethod]
    [DataRow("search")]
    [DataRow("detail")]
    public async Task DirectoryRoundTrip_RestoresSearchAndDetailContextWithoutStaleDrafts(string stage)
    {
        var state = new EmployeeDirectoryDto(new("Mina", "Engineering"), new("engineer", "Engineering"),
            stage, stage == "detail" ? "EMP-1002" : null);
        var snapshot = Envelope("employee-directory", SnapshotJson.Capture(state));
        var session = EditorRegistry.Restore(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id), new object());
        var restored = Assert.IsInstanceOfType<EmployeeDirectoryDto>(session.Parameters[nameof(EmployeeDirectoryView.State)]);

        Assert.AreEqual(typeof(EmployeeDirectoryView), session.ComponentType);
        Assert.AreEqual(stage == "detail" ? "/employees/EMP-1002" : "/employees", EditorRegistry.RouteFor(snapshot));
        Assert.AreEqual(state, restored);
        Assert.IsNotNull(restored.Applied);
        CollectionAssert.AreEqual(new[] { "EMP-1001", "EMP-1002" },
            EmployeeData.Search(restored.Applied).Select(employee => employee.Id).ToArray());
        Assert.HasCount(1, EmployeeData.Search(restored.Draft));
        if (stage == "detail")
            Assert.AreEqual("Mina Rowan", EmployeeData.RequireEmployee(restored.SelectedEmployeeId!).FullName);

        var callback = Assert.IsInstanceOfType<EventCallback<EmployeeDirectoryDto>>(
            session.Parameters[nameof(EmployeeDirectoryView.StateChanged)]);
        await callback.InvokeAsync(restored with { Stage = "search", Draft = new("coordinator", "People") });
        var captured = SnapshotJson.ReadState<EmployeeDirectoryDto>(session.CaptureState());
        Assert.AreEqual(new EmployeeSearchDto("coordinator", "People"), captured.Draft);
        Assert.AreEqual(state.Applied, captured.Applied);
        Assert.AreEqual(state.SelectedEmployeeId, captured.SelectedEmployeeId);
        Assert.AreEqual("search", captured.Stage);
    }

    [TestMethod]
    public void DirectoryRoundTrip_DistinguishesUnsearchedFromZeroResults()
    {
        var fresh = EditorRegistry.Create("employee-directory", new object());
        var unsearched = SnapshotJson.ReadState<EmployeeDirectoryDto>(fresh.CaptureState());
        Assert.IsNull(unsearched.Applied);
        Assert.IsNull(unsearched.SelectedEmployeeId);
        var empty = unsearched with { Draft = new("no-such-employee", "All"), Applied = new("no-such-employee", "All") };
        var snapshot = Envelope("employee-directory", SnapshotJson.Capture(empty));
        var restored = SnapshotJson.ReadState<EmployeeDirectoryDto>(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id).State);
        Assert.IsNotNull(restored.Applied);
        Assert.IsEmpty(EmployeeData.Search(restored.Applied));
    }

    [TestMethod]
    [DataRow("unknown-employee")]
    [DataRow("outside-results")]
    [DataRow("unknown-stage")]
    [DataRow("unknown-draft-department")]
    [DataRow("unknown-applied-department")]
    [DataRow("missing-selection")]
    [DataRow("selection-without-search")]
    public void DirectoryDeserialize_InvalidSearchOrDetailContext_IsExplicitlyRejected(string scenario)
    {
        var valid = new EmployeeDirectoryDto(new("engineer", "Engineering"), new("engineer", "Engineering"),
            "detail", "EMP-1002");
        var invalid = scenario switch
        {
            "unknown-employee" => valid with { SelectedEmployeeId = "EMP-9999" },
            "outside-results" => valid with { SelectedEmployeeId = "EMP-1005" },
            "unknown-stage" => valid with { Stage = "unexpected" },
            "unknown-draft-department" => valid with { Draft = new("", "Unknown") },
            "unknown-applied-department" => valid with { Applied = new("", "Unknown") },
            "missing-selection" => valid with { SelectedEmployeeId = null },
            "selection-without-search" => valid with { Stage = "search", Applied = null },
            _ => throw new AssertFailedException("Unknown test scenario.")
        };
        var snapshot = Envelope("employee-directory", SnapshotJson.Capture(valid));
        var json = SnapshotJson.Serialize(snapshot).Replace(
            snapshot.State.GetRawText(), SnapshotJson.Capture(invalid).GetRawText());
        Assert.ThrowsExactly<SnapshotDataException>(() => SnapshotJson.Deserialize(json, snapshot.Id));
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("""{"schemaVersion":99}""")]
    public void Deserialize_InvalidJsonOrMissingEnvelopeFields_IsRejected(string json) =>
        Assert.ThrowsExactly<SnapshotDataException>(() => SnapshotJson.Deserialize(json, Guid.NewGuid()));

    [TestMethod]
    public void Deserialize_UnknownOrLegacyComponentWrongVersionOrMismatchedState_IsRejected()
    {
        var snapshot = Envelope("employee-profile",
            SnapshotJson.Capture(new EmployeeProfileDto("", "", "People", "", "", null, "", false)));
        var validJson = SnapshotJson.Serialize(snapshot);
        foreach (var name in new[] { "Arbitrary.Namespace.Component, Assembly", "workpad", "note-card", "catalog-browser" })
            Assert.ThrowsExactly<SnapshotDataException>(() =>
                SnapshotJson.Deserialize(validJson.Replace("employee-profile", name), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("\"schemaVersion\":2", "\"schemaVersion\":1"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("employee-profile", "employee-onboarding"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("\"isRemote\":false", "\"unexpected\":false"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() => EditorRegistry.Create("System.String", new object()));
    }

    [TestMethod]
    public void Deserialize_WrongIdOrDuplicateOnboardingTasks_IsRejected()
    {
        var task = new OnboardingTaskDto(Guid.NewGuid(), "Prepare equipment", false);
        var state = new EmployeeOnboardingDto("", "Operations", null, "", [task]);
        var snapshot = Envelope("employee-onboarding", SnapshotJson.Capture(state));
        var json = SnapshotJson.Serialize(snapshot);
        Assert.ThrowsExactly<SnapshotDataException>(() => SnapshotJson.Deserialize(json, Guid.NewGuid()));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Serialize(snapshot with { State = SnapshotJson.Capture(state with { Tasks = [task, task] }) }));
    }

    [TestMethod]
    [DataRow("employee-profile", "/profile")]
    [DataRow("employee-onboarding", "/onboarding")]
    public void RestoredPageUrl_UsesAllowlistedRouteAndExplicitSnapshotRequest(string componentName, string route)
    {
        var session = EditorRegistry.Create(componentName, new object());
        var snapshot = Envelope(componentName, session.CaptureState());
        var first = EditorRegistry.RestoredPageUrl(snapshot);
        var second = EditorRegistry.RestoredPageUrl(snapshot);
        Assert.StartsWith($"{route}?snapshot={snapshot.Id:N}&restore=", first);
        Assert.AreNotEqual(first, second, "Each explicit open must be able to reapply the same saved snapshot.");
    }

    [TestMethod]
    public async Task PageAndInlineRestores_OwnSeparateMutableListsAndReapplyOriginalState()
    {
        var original = new EmployeeOnboardingDto("Original starter", "People", null, "Original notes",
            [new(Guid.NewGuid(), "Original task", false)]);
        var snapshot = Envelope("employee-onboarding", SnapshotJson.Capture(original));
        var workspaces = new EmployeeWorkspaces();
        workspaces.Apply(snapshot);
        var inline = EditorRegistry.Restore(snapshot, new object());
        var inlineState = Assert.IsInstanceOfType<EmployeeOnboardingDto>(
            inline.Parameters[nameof(EmployeeOnboardingEditor.State)]);
        Assert.AreNotSame(workspaces.Onboarding.Tasks, inlineState.Tasks);
        inlineState.Tasks.Clear();
        Assert.HasCount(1, workspaces.Onboarding.Tasks);
        var callback = Assert.IsInstanceOfType<EventCallback<EmployeeOnboardingDto>>(
            inline.Parameters[nameof(EmployeeOnboardingEditor.StateChanged)]);
        await callback.InvokeAsync(inlineState with { EmployeeName = "Inline edit" });
        Assert.AreEqual("Original starter", workspaces.Onboarding.EmployeeName);
        workspaces.Onboarding = workspaces.Onboarding with { Notes = "Page edit" };
        workspaces.Apply(snapshot);
        Assert.AreEqual("Original notes", workspaces.Onboarding.Notes);
        var reopenedInline = EditorRegistry.Restore(snapshot, new object());
        var reopenedState = SnapshotJson.ReadState<EmployeeOnboardingDto>(reopenedInline.CaptureState());
        Assert.AreEqual("Original starter", reopenedState.EmployeeName);
        Assert.HasCount(1, reopenedState.Tasks);
    }

    private static SnapshotDto Envelope(string componentName, System.Text.Json.JsonElement state)
    {
        var now = DateTimeOffset.UtcNow;
        return new(2, Guid.NewGuid(), "Test workspace", now, now.AddMinutes(30), componentName, state);
    }
}
