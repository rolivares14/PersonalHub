using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Vault;

namespace PersonalHub.Core.Reports;

/// <summary>A line with a bar. Percent is 0-100.</summary>
public sealed record ReportLine(string Title, string Detail, double Percent, string Note, IRecord? Record = null)
{
    public override string ToString() => Title;
}

/// <summary>What happened in a period, across the whole app. Project progress and overdue tasks are always as of today.</summary>
public sealed record WorkspaceReport
{
    private const int BiggestExpenses = 5;

    public DateOnly From { get; private init; }
    public DateOnly To { get; private init; }
    public decimal Income { get; private init; }
    public decimal Expenses { get; private init; }

    /// <summary>What was spent in the same stretch of time just before, or null when that has no spending to compare with.</summary>
    public decimal? PreviousExpenses { get; private init; }
    public IReadOnlyList<ReportLine> Spending { get; private init; } = [];
    public IReadOnlyList<TransactionLine> Biggest { get; private init; } = [];
    public IReadOnlyList<ReportLine> Projects { get; private init; } = [];
    public int OverdueTasks { get; private init; }
    public int PersonalEntries { get; private init; }
    public int ProjectEntries { get; private init; }
    public int DocumentsAdded { get; private init; }
    public int DocumentsEdited { get; private init; }

    public static WorkspaceReport Create(ProjectsSnapshot projects, VaultSnapshot vault, FinanceSnapshot finance, FinancePeriod period, DateOnly today)
    {
        var (from, to) = FinanceSnapshot.RangeOf(period, today);
        bool InPeriod(DateOnly date) => date >= from && date <= to;
        bool IsOverdue(ProjectTask t) => t.Status != ProjectTaskStatus.Done && t.Due < today;

        var expenses = finance.Total(TransactionKind.Expense, from, to);
        var previous = Before(period, from, to) is var (start, end) ? finance.Total(TransactionKind.Expense, start, end) : 0;
        var added = vault.Documents.Count(d => InPeriod(DateOnly.FromDateTime(d.Created)));
        return new()
        {
            From = from,
            To = to,
            Income = finance.Total(TransactionKind.Income, from, to),
            Expenses = expenses,
            PreviousExpenses = previous == 0 ? null : previous,
            Spending = finance.CategoryTotals(from, to)
                .Select(g => new ReportLine(g.Category.Length == 0 ? "No category" : g.Category, $"{g.Amount:C2}", FinanceSnapshot.PercentOf(g.Amount, expenses), $"{FinanceSnapshot.PercentOf(g.Amount, expenses):0}%"))
                .ToList(),
            Biggest = finance.FindTransactions(TransactionKind.Expense, "", from, to).OrderByDescending(t => t.Transaction.Amount).Take(BiggestExpenses).ToList(),
            Projects = projects.Projects
                .OrderBy(p => p.Status)
                .Select(p => Line(new ProjectBoard(p, projects), projects.Tasks.Count(t => t.ProjectId == p.Id && IsOverdue(t))))
                .ToList(),
            OverdueTasks = projects.Tasks.Count(IsOverdue),
            PersonalEntries = projects.Journal.Count(j => j.ProjectId is null && InPeriod(j.Date)),
            ProjectEntries = projects.Journal.Count(j => j.ProjectId is not null && InPeriod(j.Date)),
            DocumentsAdded = added,
            DocumentsEdited = vault.Documents.Count(d => InPeriod(DateOnly.FromDateTime(d.Edited))),
        };
    }

    private static ReportLine Line(ProjectBoard board, int overdue)
    {
        var tasks = board.Tasks.Count == 0 ? "No tasks" : $"{board.Tasks.Count(t => t.IsDone)} of {board.Tasks.Count} tasks done";
        return new(board.Name, ProjectBoard.StatusName(board.Project.Status), board.Percent, overdue == 0 ? tasks : $"{tasks}, {overdue} overdue", board.Project);
    }

    /// <summary>The same stretch of time one period earlier, so a month that is still running is compared with the same days of the last one.</summary>
    private static (DateOnly From, DateOnly To)? Before(FinancePeriod period, DateOnly from, DateOnly to) => period switch
    {
        FinancePeriod.ThisMonth => (from.AddMonths(-1), to.AddMonths(-1)),
        FinancePeriod.LastMonth => (from.AddMonths(-1), from.AddDays(-1)),
        FinancePeriod.LastThreeMonths => (from.AddMonths(-3), to.AddMonths(-3)),
        _ => null,
    };
}
