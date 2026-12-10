using BlazorRedisSnapshots.Web.Snapshots;

namespace BlazorRedisSnapshots.Web.Employees;

public sealed record EmployeeRecord(
    string Id, string FullName, string JobTitle, string Department, string Email,
    string Location, DateOnly StartDate, string About);

public static class EmployeeData
{
    public static IReadOnlyList<string> Departments { get; } = ["Engineering", "People", "Operations"];

    private static readonly IReadOnlyList<EmployeeRecord> Employees =
    [
        new("EMP-1001", "Avery Vale", "Software engineer", "Engineering", "avery.vale@example.test",
            "Horizon office", new(2025, 4, 7), "Works on accessible internal tools and documentation."),
        new("EMP-1002", "Mina Rowan", "Platform engineer", "Engineering", "mina.rowan@example.test",
            "Remote", new(2024, 9, 2), "Focuses on developer workflows and reliable systems."),
        new("EMP-1003", "Noah Brook", "People coordinator", "People", "noah.brook@example.test",
            "Horizon office", new(2025, 1, 13), "Helps new colleagues prepare for their first week."),
        new("EMP-1004", "Iris Meadow", "Learning specialist", "People", "iris.meadow@example.test",
            "Remote", new(2023, 6, 5), "Creates practical learning materials for growing teams."),
        new("EMP-1005", "Leo Finch", "Operations analyst", "Operations", "leo.finch@example.test",
            "Harbor office", new(2024, 3, 18), "Supports day-to-day planning and team coordination."),
        new("EMP-1006", "Sora Field", "Workplace coordinator", "Operations", "sora.field@example.test",
            "Harbor office", new(2025, 8, 11), "Organizes welcoming spaces and shared equipment.")
    ];

    public static IReadOnlyList<EmployeeRecord> Search(EmployeeSearchDto criteria)
    {
        ValidateCriteria(criteria);
        var keyword = criteria.Keyword.Trim();
        return Employees.Where(employee =>
                (criteria.Department == "All" || employee.Department == criteria.Department) &&
                (employee.FullName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                 employee.JobTitle.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(employee => employee.FullName, StringComparer.Ordinal)
            .ToList();
    }

    public static EmployeeRecord RequireEmployee(string id) =>
        Employees.FirstOrDefault(employee => employee.Id == id)
        ?? throw new SnapshotDataException("The selected fictional employee does not exist.");

    public static void Validate(EmployeeDirectoryDto state)
    {
        ValidateCriteria(state.Draft);
        if (state.Applied is not null)
            ValidateCriteria(state.Applied);
        if (state.Stage is not ("search" or "detail"))
            throw new SnapshotDataException("The saved employee directory stage is invalid.");
        if (state.SelectedEmployeeId is not null &&
            (state.Applied is null || !Search(state.Applied).Any(employee => employee.Id == state.SelectedEmployeeId)))
            throw new SnapshotDataException("The selected employee is not in the saved search results.");
        if (state.Stage == "detail" && state.SelectedEmployeeId is null)
            throw new SnapshotDataException("An employee detail workspace must select an employee.");
    }

    private static void ValidateCriteria(EmployeeSearchDto criteria)
    {
        if (criteria is null || criteria.Keyword is null || criteria.Keyword.Length > 120 ||
            (criteria.Department != "All" && !Departments.Contains(criteria.Department)))
            throw new SnapshotDataException("The saved employee search conditions are invalid.");
    }
}
