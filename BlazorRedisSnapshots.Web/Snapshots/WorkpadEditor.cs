namespace BlazorRedisSnapshots.Web.Snapshots;

public sealed class WorkpadEditor
{
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Priority { get; set; } = "Normal";
    public DateOnly? DueDate { get; set; }
    public List<WorkItemEditor> Items { get; set; } = [];

    public WorkpadDto ToDto() => new(Title, Notes, Priority, DueDate,
        Items.Select(item => new WorkItemDto(item.Id, item.Text, item.IsDone)).ToList());

    public static WorkpadEditor FromDto(WorkpadDto state) => new()
    {
        Title = state.Title,
        Notes = state.Notes,
        Priority = state.Priority,
        DueDate = state.DueDate,
        Items = state.Items.Select(item => new WorkItemEditor
        {
            Id = item.Id, Text = item.Text, IsDone = item.IsDone
        }).ToList()
    };
}

public sealed class WorkItemEditor
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public bool IsDone { get; set; }
}
