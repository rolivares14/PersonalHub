using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;

namespace PersonalHub.Core.Dashboard;

public sealed record AccountBalance(string Name, string Glyph, decimal Balance);

public sealed record FocusTask(Guid Id, string Title, bool IsDone);

public sealed record ComingUp(DateOnly Date, string Title);

/// <summary>Everything the Dashboard shows, summarised from the other pages.</summary>
public sealed record DashboardSnapshot
{
    private const int FocusLimit = 8;
    private const int ComingUpLimit = 5;

    public static DashboardSnapshot Empty { get; } = new();

    public int ActiveProjects { get; init; }
    public int OpenTasks { get; init; }
    public int Documents { get; init; }
    public IReadOnlyList<AccountBalance> Accounts { get; init; } = [];

    /// <summary>One entry per day for the last 30 days, oldest first.</summary>
    public IReadOnlyList<DatedAmount> Spending { get; init; } = [];
    public decimal PreviousSpending { get; init; }
    public IReadOnlyList<FocusTask> Focus { get; init; } = [];
    public IReadOnlyList<ComingUp> ComingUp { get; init; } = [];

    /// <summary>With everything set aside so far counted as saved.</summary>
    public SavingsGoal? SavingsGoal { get; init; }

    public decimal NetWorth => Accounts.Sum(a => a.Balance);
    public decimal TotalSpending => Spending.Sum(s => s.Amount);

    /// <summary>Change against the previous 30 days, or null when there is nothing to compare with.</summary>
    public double? SpendingChange =>
        PreviousSpending > 0 ? (double)((TotalSpending - PreviousSpending) / PreviousSpending) : null;

    public static DashboardSnapshot From(ProjectsSnapshot projects, FinanceSnapshot finance, IReadOnlyList<Reminder> reminders, int documents, DateOnly today)
    {
        var active = projects.Projects.Where(p => p.Status == ProjectStatus.Active).Select(p => p.Id).ToHashSet();
        var bills = finance.BillsDueWithin(today, 14).Select(b => new ComingUp(b.Due, $"{b.Name} due"));
        var milestones = projects.Milestones
            .Where(m => active.Contains(m.ProjectId) && m.Due >= today && m.Due <= today.AddDays(14))
            .Select(m => new ComingUp(m.Due!.Value, m.Name));
        var reminded = reminders.Where(r => !r.IsDone && r.Date <= today.AddDays(14)).Select(r => new ComingUp(r.Date, r.Title));
        var goals = finance.Goals.Select(g => g with { Saved = finance.SavedFor(g) }).ToList();
        return new()
        {
            ActiveProjects = projects.ActiveProjects,
            OpenTasks = projects.OpenTasks,
            Documents = documents,
            Accounts = finance.AccountLines.Select(a => new AccountBalance(a.Account.Name, GlyphFor(a.Account.Kind), a.Balance)).ToList(),
            Spending = finance.Transactions.Any(t => t.Kind == TransactionKind.Expense)
                ? finance.DailySpending(today.AddDays(-29), today) : [],
            PreviousSpending = finance.Total(TransactionKind.Expense, today.AddDays(-59), today.AddDays(-30)),
            Focus = FocusFor(projects, active, today),
            ComingUp = bills.Concat(milestones).Concat(reminded).OrderBy(r => r.Date).Take(ComingUpLimit).ToList(),
            SavingsGoal = goals.FirstOrDefault(g => g.Saved < g.Target) ?? goals.FirstOrDefault(),
        };
    }

    /// <summary>Running total by day, so the last point equals <see cref="TotalSpending"/>.</summary>
    public IReadOnlyList<DatedAmount> CumulativeSpending()
    {
        var total = 0m;
        return Spending.Select(s => s with { Amount = total += s.Amount }).ToList();
    }

    /// <summary>Overdue tasks, tasks due in the next week, and tasks from the past week that are already done.</summary>
    private static List<FocusTask> FocusFor(ProjectsSnapshot projects, HashSet<Guid> active, DateOnly today) =>
        projects.Tasks
            .Where(t => active.Contains(t.ProjectId) && t.Due < today.AddDays(7))
            .Where(t => t.Status != ProjectTaskStatus.Done || t.Due > today.AddDays(-7))
            .OrderBy(t => t.Due)
            .Take(FocusLimit)
            .Select(t => new FocusTask(t.Id, t.Title, t.Status == ProjectTaskStatus.Done))
            .ToList();

    private static string GlyphFor(AccountKind kind) => kind switch
    {
        AccountKind.Investment => "\uE9D2",
        AccountKind.CreditCard => "\uE8C7",
        _ => "\uE825",
    };
}
