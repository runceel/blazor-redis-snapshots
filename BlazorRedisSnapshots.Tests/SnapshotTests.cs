using BlazorRedisSnapshots.Web.Components.Editors;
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
