using BlazorRedisSnapshots.Web.Snapshots;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
public sealed class SnapshotTests
{
    [TestMethod]
    public void JsonRoundTrip_RebuildsEveryEditorValueWithoutSharingRows()
    {
        var editor = new WorkpadEditor
        {
            Title = "A quiet afternoon",
            Notes = "Line one\nLine two",
            Priority = "High",
            DueDate = new DateOnly(2026, 12, 20),
            Items = [new() { Text = "Read", IsDone = true }, new() { Text = "Write" }]
        };
        var now = DateTimeOffset.UtcNow;
        var snapshot = new SnapshotDto(1, Guid.NewGuid(), "First draft", now,
            now.AddMinutes(30), editor.ToDto());
        var json = SnapshotJson.Serialize(snapshot);

        editor.Title = "Changed";
        editor.Items[0].Text = "Changed";
        editor.Items.RemoveAt(1);
        var restored = WorkpadEditor.FromDto(SnapshotJson.Deserialize(json, snapshot.Id).State);

        Assert.AreEqual("A quiet afternoon", restored.Title);
        Assert.AreEqual("Line one\nLine two", restored.Notes);
        Assert.AreEqual("High", restored.Priority);
        Assert.AreEqual(new DateOnly(2026, 12, 20), restored.DueDate);
        Assert.HasCount(2, restored.Items);
        Assert.AreEqual("Read", restored.Items[0].Text);
        Assert.IsTrue(restored.Items[0].IsDone);
        Assert.AreEqual("Write", restored.Items[1].Text);
        Assert.IsFalse(restored.Items[1].IsDone);
        Assert.AreEqual(snapshot.State.Items[0].Id, restored.Items[0].Id);
        restored.Items[0].Text = "Edited after restore";
        Assert.AreEqual("Read", snapshot.State.Items[0].Text);
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("""{"version":99}""")]
    public void Deserialize_InvalidJsonOrSchema_IsExplicitlyRejected(string json)
    {
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(json, Guid.NewGuid()));
    }

    [TestMethod]
    public void Deserialize_WrongIdOrDuplicateRows_IsRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var row = new WorkItemDto(Guid.NewGuid(), "One", false);
        var snapshot = new SnapshotDto(1, Guid.NewGuid(), "Test", now, now.AddMinutes(30),
            new("", "", "Normal", null, [row]));
        var json = SnapshotJson.Serialize(snapshot);
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Deserialize(json, Guid.NewGuid()));
        Assert.ThrowsExactly<SnapshotDataException>(() =>
            SnapshotJson.Serialize(snapshot with { State = snapshot.State with { Items = [row, row] } }));
    }
}
