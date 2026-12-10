namespace BlazorRedisSnapshots.Web.Snapshots;

public sealed class NoteCardEditor
{
    public string Heading { get; set; } = "";
    public string Body { get; set; } = "";
    public string Theme { get; set; } = "Sand";
    public bool IsPinned { get; set; }

    public NoteCardDto ToDto() => new(Heading, Body, Theme, IsPinned);

    public static NoteCardEditor FromDto(NoteCardDto dto) => new()
    {
        Heading = dto.Heading, Body = dto.Body, Theme = dto.Theme, IsPinned = dto.IsPinned
    };
}
