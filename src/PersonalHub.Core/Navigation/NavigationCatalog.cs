namespace PersonalHub.Core.Navigation;

/// <summary>The single list of pages used by both the sidebar and the search box.</summary>
public static class NavigationCatalog
{
    public const string DashboardKey = "dashboard";
    public const string VaultKey = "vault";
    public const string ProjectsKey = "projects";
    public const string JournalKey = "journal";
    public const string FinanceKey = "finance";
    public const string FitnessKey = "fitness";
    public const string SearchKey = "search";
    public const string RemindersKey = "reminders";
    public const string ReportsKey = "reports";
    public const string CalendarKey = "calendar";
    public const string SettingsKey = "settings";

    public static IReadOnlyList<NavigationDestination> All { get; } =
    [
        new(DashboardKey, "Dashboard", "Your projects, tasks, money, and documents at a glance.", "\uECA5",
            NavigationGroup.Main, "Nothing to show yet", "Your overview will appear here once there is something to track."),
        new(VaultKey, "Knowledge Vault", "Documents, notes, PDFs, and your personal library.", "\uE8F1",
            NavigationGroup.Main, "No documents yet", "Notes and files you add will appear here."),
        new(ProjectsKey, "Projects", "Tasks, milestones, and a coding journal for each project.", "\uE9D5",
            NavigationGroup.Main, "No projects yet", "Projects you create will appear here."),
        new(JournalKey, "Journal", "Your personal journal.", "\uE82D",
            NavigationGroup.Main, "No entries yet", "Write about your day, an idea, or anything else you want to keep."),
        new(FinanceKey, "Finance Manager", "Accounts, budgets, bills, savings, debt, and investments.", "\uE8C7",
            NavigationGroup.Main, "No accounts yet", "Accounts and transactions you add will appear here."),
        new(FitnessKey, "Fitness", "Steps, workouts, and weight against your targets.", "\uE95E",
            NavigationGroup.Main, "Nothing logged yet", "Log a day to start your history."),
        new(SearchKey, "Search", "Find anything in your workspace.", "\uE721",
            NavigationGroup.Workspace, "Search everything", "Type any words from a document, project, task, journal entry, or transaction."),
        new(RemindersKey, "Reminders", "Things you asked to be reminded about.", "\uE916",
            NavigationGroup.Workspace, "No reminders", "Add one, and the bell at the top will show it when it is due."),
        new(CalendarKey, "Calendar", "Due dates, bills, reminders, and milestones by day.", "\uE787",
            NavigationGroup.Workspace, "Nothing scheduled", "Dated items will appear here."),
        new(ReportsKey, "Reports", "Summaries across your workspace.", "\uE9D2",
            NavigationGroup.Workspace, "No reports yet", "Reports will be available once there is data to summarize."),
        new(SettingsKey, "Settings", "Appearance and app information.", "\uE713",
            NavigationGroup.Workspace, "", ""),
    ];

    public static NavigationDestination? Find(string? key) =>
        All.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Title matches first (prefix before substring), then description matches.</summary>
    public static IReadOnlyList<NavigationDestination> Search(string? query)
    {
        var text = query?.Trim() ?? "";
        if (text.Length == 0)
        {
            return All;
        }

        return All
            .Select(d => (Destination: d, Rank: Rank(d, text)))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank)
            .Select(x => x.Destination)
            .ToList();
    }

    private static int Rank(NavigationDestination d, string text)
    {
        if (d.Title.StartsWith(text, StringComparison.OrdinalIgnoreCase)) return 0;
        if (d.Title.Contains(text, StringComparison.OrdinalIgnoreCase)) return 1;
        if (d.Description.Contains(text, StringComparison.OrdinalIgnoreCase)) return 2;
        return -1;
    }
}
