using BlazorRedisSnapshots.Web.Snapshots;

namespace BlazorRedisSnapshots.Web.Catalog;

public sealed record CatalogItem(
    string Id, string Title, string Category, string Summary, string Body, int Minutes);

public static class CatalogData
{
    public static IReadOnlyList<string> Categories { get; } = ["All", "Reading", "Writing", "Planning"];

    private static readonly IReadOnlyList<CatalogItem> Items =
    [
        new("focused-reading", "Focused reading", "Reading",
            "Make a little room for your next chapter.",
            "Choose a short section, set aside distractions, and read at a comfortable pace. Finish by writing one question you would like to explore.", 15),
        new("reading-journal", "Reading journal", "Reading",
            "Turn a reading session into a few lasting notes.",
            "Record the title and a passage that caught your attention. Add a short reflection in your own words and one idea to return to another day.", 10),
        new("story-starter", "Story starter", "Writing",
            "Begin a small story with a simple observation.",
            "Pick an ordinary place and notice three details. Imagine one thing changing, then write a scene without worrying about a perfect ending.", 20),
        new("writing-notes", "Writing notes", "Writing",
            "Collect a handful of ideas before drafting.",
            "Write down a question, a useful example, and a possible opening sentence. Group related notes and choose just one direction for a first draft.", 10),
        new("weekly-planning", "Weekly planning", "Planning",
            "Create a short, realistic plan for the week.",
            "Choose three priorities and leave space for breaks and unexpected work. Give each priority a small next step instead of filling every available hour.", 15),
        new("workspace-reset", "Workspace reset", "Planning",
            "Prepare a calm place for the next activity.",
            "Put away materials you no longer need, keep the next task visible, and make a short note of where to begin when you return.", 5)
    ];

    public static IReadOnlyList<CatalogItem> Search(CatalogCriteriaDto criteria)
    {
        ValidateCriteria(criteria);
        var keyword = criteria.Keyword.Trim();
        return Items.Where(item =>
                (criteria.Category == "All" || item.Category == criteria.Category) &&
                (item.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                 item.Summary.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(item => item.Title, StringComparer.Ordinal)
            .ToList();
    }

    public static CatalogItem RequireItem(string id) =>
        Items.FirstOrDefault(item => item.Id == id)
        ?? throw new SnapshotDataException("The selected catalog item does not exist.");

    public static void Validate(CatalogBrowserDto state)
    {
        ValidateCriteria(state.Draft);
        if (state.Applied is not null)
            ValidateCriteria(state.Applied);
        if (state.Stage is not ("search" or "detail"))
            throw new SnapshotDataException("The saved catalog stage is invalid.");
        if (state.SelectedItemId is not null &&
            (state.Applied is null || !Search(state.Applied).Any(item => item.Id == state.SelectedItemId)))
            throw new SnapshotDataException("The selected catalog item is not in the saved search results.");
        if (state.Stage == "detail" && state.SelectedItemId is null)
            throw new SnapshotDataException("A catalog detail snapshot must select an item.");
    }

    private static void ValidateCriteria(CatalogCriteriaDto criteria)
    {
        if (criteria is null || criteria.Keyword is null || criteria.Keyword.Length > 120 ||
            !Categories.Contains(criteria.Category))
            throw new SnapshotDataException("The saved catalog search conditions are invalid.");
    }
}
