using BlazorRedisSnapshots.Web.Components.Editors;
using BlazorRedisSnapshots.Web.Snapshots;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
public sealed class SnapshotTests
{
    [TestMethod]
    public void WorkpadRoundTrip_RebuildsEveryValueAndCreatesIndependentDynamicParameters()
    {
        var editor = new WorkpadEditor
        {
            Title = "A quiet afternoon", Notes = "Line one\nLine two", Priority = "High",
            DueDate = new DateOnly(2026, 12, 20),
            Items = [new() { Text = "Read", IsDone = true }, new() { Text = "Write" }]
        };
        var snapshot = Envelope("workpad", SnapshotJson.Capture(editor.ToDto()));
        var json = SnapshotJson.Serialize(snapshot);
        editor.Title = "Changed";
        editor.Items[0].Text = "Changed";
        editor.Items.RemoveAt(1);

        var session = EditorRegistry.Restore(SnapshotJson.Deserialize(json, snapshot.Id));
        var restored = Assert.IsInstanceOfType<WorkpadEditor>(session.Parameters[nameof(WorkpadForm.Model)]);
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
    }

    [TestMethod]
    public void NoteCardRoundTrip_UsesDifferentComponentAndRestoresItsOwnDto()
    {
        var note = new NoteCardDto("A thought", "First line\nSecond line", "Lilac", true);
        var snapshot = Envelope("note-card", SnapshotJson.Capture(note));
        var restoredEnvelope = SnapshotJson.Deserialize(SnapshotJson.Serialize(snapshot), snapshot.Id);
        var session = EditorRegistry.Restore(restoredEnvelope);
        var model = Assert.IsInstanceOfType<NoteCardEditor>(session.Parameters[nameof(NoteCardForm.Model)]);

        Assert.AreEqual(typeof(NoteCardForm), session.ComponentType);
        Assert.AreEqual("note-card", session.ComponentName);
        Assert.AreEqual(note, model.ToDto());
        model.Body = "Edited after restore";
        Assert.AreEqual(note, SnapshotJson.ReadState<NoteCardDto>(restoredEnvelope.State));
        Assert.AreEqual("Edited after restore", SnapshotJson.ReadState<NoteCardDto>(session.CaptureState()).Body);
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
            EditorRegistry.Create("System.String"));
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
