using BlazorRedisSnapshots.Web.Components.Editors;
using BlazorRedisSnapshots.Web.Catalog;
using BlazorRedisSnapshots.Web.Snapshots;
using Microsoft.AspNetCore.Components;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
public sealed class SnapshotTests
{
    [TestMethod]
    public async Task WorkpadRoundTrip_RebuildsAllValuesAndCapturesLatestChildCallback()
    {
        var editor = new WorkpadDto("A quiet afternoon", "Line one\nLine two", "High",
            new DateOnly(2026, 12, 20),
            [new(Guid.NewGuid(), "Read", true), new(Guid.NewGuid(), "Write", false)]);
        var snapshot = Envelope("workpad", SnapshotJson.Capture(editor));
        var json = SnapshotJson.Serialize(snapshot);
        editor.Items[0] = editor.Items[0] with { Text = "Changed" };
        editor.Items.RemoveAt(1);

        var session = EditorRegistry.Restore(SnapshotJson.Deserialize(json, snapshot.Id), new object());
        var restored = Assert.IsInstanceOfType<WorkpadDto>(session.Parameters[nameof(WorkpadForm.State)]);
        Assert.AreEqual(typeof(WorkpadForm), session.ComponentType);
        Assert.AreEqual("workpad", session.ComponentName);
        Assert.AreEqual("A quiet afternoon", restored.Title);
        Assert.AreEqual("Line one\nLine two", restored.Notes);
        Assert.AreEqual("High", restored.Priority);
        Assert.AreEqual(new DateOnly(2026, 12, 20), restored.DueDate);
        Assert.HasCount(2, restored.Items);
        Assert.AreEqual("Read", restored.Items[0].Text);
        Assert.IsTrue(restored.Items[0].IsDone);
        Assert.AreEqual("Write", restored.Items[1].Text);
        Assert.IsFalse(restored.Items[1].IsDone);
        Assert.AreNotSame(editor.Items[0], restored.Items[0]);

        var callback = Assert.IsInstanceOfType<EventCallback<WorkpadDto>>(session.Parameters[nameof(WorkpadForm.StateChanged)]);
        await callback.InvokeAsync(restored with
        {
            Notes = "A child's latest edit",
            Items = [restored.Items[0] with { Text = "Updated child row", IsDone = false }]
        });
        var captured = SnapshotJson.ReadState<WorkpadDto>(session.CaptureState());
        Assert.AreEqual("A child's latest edit", captured.Notes);
        Assert.HasCount(1, captured.Items);
        Assert.AreEqual("Updated child row", captured.Items[0].Text);
        Assert.IsFalse(captured.Items[0].IsDone);
        var current = Assert.IsInstanceOfType<WorkpadDto>(session.Parameters[nameof(WorkpadForm.State)]);
        Assert.AreEqual(captured.Notes, current.Notes);
        CollectionAssert.AreEqual(captured.Items, current.Items);
    }

    [TestMethod]
    public async Task NoteCardRoundTrip_UsesDifferentComponentAndCapturesLatestChildCallback()
    {
        var note = new NoteCardDto("A thought", "First line\nSecond line", "Lilac", true);
        var snapshot = Envelope("note-card", SnapshotJson.Capture(note));
        var restoredEnvelope = SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id);
        var session = EditorRegistry.Restore(restoredEnvelope, new object());
        var model = Assert.IsInstanceOfType<NoteCardDto>(session.Parameters[nameof(NoteCardForm.State)]);

        Assert.AreEqual(typeof(NoteCardForm), session.ComponentType);
        Assert.AreEqual("note-card", session.ComponentName);
        Assert.AreEqual(note, model);
        var callback = Assert.IsInstanceOfType<EventCallback<NoteCardDto>>(session.Parameters[nameof(NoteCardForm.StateChanged)]);
        await callback.InvokeAsync(model with { Body = "Edited after restore", Theme = "Mint", IsPinned = false });
        Assert.AreEqual(note, SnapshotJson.ReadState<NoteCardDto>(restoredEnvelope.State));
        Assert.AreEqual("Edited after restore", SnapshotJson.ReadState<NoteCardDto>(session.CaptureState()).Body);
        Assert.AreEqual("Mint", SnapshotJson.ReadState<NoteCardDto>(session.CaptureState()).Theme);
        Assert.IsFalse(SnapshotJson.ReadState<NoteCardDto>(session.CaptureState()).IsPinned);
    }

    [TestMethod]
    [DataRow("search")]
    [DataRow("detail")]
    public async Task CatalogRoundTrip_RestoresSearchAndDetailContextWithoutStaleDrafts(string stage)
    {
        var state = new CatalogBrowserDto(new("journal", "Reading"), new("reading", "Reading"),
            stage, stage == "detail" ? "reading-journal" : null);
        var snapshot = Envelope("catalog-browser", SnapshotJson.Capture(state));
        var session = EditorRegistry.Restore(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id), new object());
        var restored = Assert.IsInstanceOfType<CatalogBrowserDto>(session.Parameters[nameof(CatalogBrowserForm.State)]);

        Assert.AreEqual(typeof(CatalogBrowserForm), session.ComponentType);
        Assert.AreEqual(state, restored);
        Assert.IsNotNull(restored.Applied);
        CollectionAssert.AreEqual(new[] { "focused-reading", "reading-journal" },
            CatalogData.Search(restored.Applied).Select(item => item.Id).ToArray());
        Assert.HasCount(1, CatalogData.Search(restored.Draft));
        if (stage == "detail")
            Assert.AreEqual("Reading journal", CatalogData.RequireItem(restored.SelectedItemId!).Title);

        var callback = Assert.IsInstanceOfType<EventCallback<CatalogBrowserDto>>(
            session.Parameters[nameof(CatalogBrowserForm.StateChanged)]);
        await callback.InvokeAsync(restored with { Stage = "search", Draft = new("writing", "Writing") });
        var captured = SnapshotJson.ReadState<CatalogBrowserDto>(session.CaptureState());
        Assert.AreEqual(new CatalogCriteriaDto("writing", "Writing"), captured.Draft);
        Assert.AreEqual(state.Applied, captured.Applied);
        Assert.AreEqual(state.SelectedItemId, captured.SelectedItemId);
        Assert.AreEqual("search", captured.Stage);
    }

    [TestMethod]
    public void CatalogRoundTrip_DistinguishesUnsearchedFromZeroResults()
    {
        var fresh = EditorRegistry.Create("catalog-browser", new object());
        var unsearched = SnapshotJson.ReadState<CatalogBrowserDto>(fresh.CaptureState());
        Assert.IsNull(unsearched.Applied);
        Assert.IsNull(unsearched.SelectedItemId);

        var empty = unsearched with { Draft = new("no-matching-guide", "All"), Applied = new("no-matching-guide", "All") };
        var snapshot = Envelope("catalog-browser", SnapshotJson.Capture(empty));
        var restored = SnapshotJson.ReadState<CatalogBrowserDto>(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id).State);
        Assert.IsNotNull(restored.Applied);
        Assert.IsEmpty(CatalogData.Search(restored.Applied));
    }

    [TestMethod]
    [DataRow("unknown-item")]
    [DataRow("outside-results")]
    [DataRow("unknown-stage")]
    [DataRow("unknown-draft-category")]
    [DataRow("unknown-applied-category")]
    [DataRow("missing-selection")]
    [DataRow("selection-without-search")]
    public void CatalogDeserialize_InvalidSearchOrDetailContext_IsExplicitlyRejected(string scenario)
    {
        var valid = new CatalogBrowserDto(new("reading", "Reading"), new("reading", "Reading"),
            "detail", "reading-journal");
        var invalid = scenario switch
        {
            "unknown-item" => valid with { SelectedItemId = "missing-guide" },
            "outside-results" => valid with { SelectedItemId = "weekly-planning" },
            "unknown-stage" => valid with { Stage = "unexpected" },
            "unknown-draft-category" => valid with { Draft = new("", "Unknown") },
            "unknown-applied-category" => valid with { Applied = new("", "Unknown") },
            "missing-selection" => valid with { SelectedItemId = null },
            "selection-without-search" => valid with { Stage = "search", Applied = null },
            _ => throw new AssertFailedException("Unknown test scenario.")
        };
        var snapshot = Envelope("catalog-browser", SnapshotJson.Capture(valid));
        // Change only state so deserialization, not just save-time validation, is exercised.
        var json = SnapshotJson.Serialize(snapshot).Replace(
            snapshot.State.GetRawText(), SnapshotJson.Capture(invalid).GetRawText());
        Assert.ThrowsExactly<SnapshotDataException>(() => SnapshotJson.Deserialize(json, snapshot.Id));
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("""{"schemaVersion":99}""")]
    public void Deserialize_InvalidJsonOrMissingEnvelopeFields_IsRejected(string json)
    {
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(json, Guid.NewGuid()));
    }

    [TestMethod]
    public void Deserialize_UnknownComponentWrongVersionOrMismatchedState_IsRejected()
    {
        var snapshot = Envelope("note-card", SnapshotJson.Capture(new NoteCardDto("", "", "Sand", false)));
        var validJson = SnapshotJson.Serialize(snapshot);
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("note-card", "Arbitrary.Namespace.Component, Assembly"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("\"schemaVersion\":1", "\"schemaVersion\":2"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("note-card", "workpad"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(validJson.Replace("\"isPinned\":false", "\"unexpected\":false"), snapshot.Id));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            EditorRegistry.Create("System.String", new object()));
    }

    [TestMethod]
    public void Deserialize_WrongIdOrDuplicateRows_IsRejected()
    {
        var row = new WorkItemDto(Guid.NewGuid(), "One", false);
        var state = new WorkpadDto("", "", "Normal", null, [row]);
        var snapshot = Envelope("workpad", SnapshotJson.Capture(state));
        var json = SnapshotJson.Serialize(snapshot);
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(json, Guid.NewGuid()));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Serialize(snapshot with { State = SnapshotJson.Capture(state with { Items = [row, row] }) }));
    }

    private static SnapshotDto Envelope(string componentName, System.Text.Json.JsonElement state)
    {
        var now = DateTimeOffset.UtcNow;
        return new(1, Guid.NewGuid(), "Test snapshot", now, now.AddMinutes(30), componentName, state);
    }
}
