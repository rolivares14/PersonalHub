using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reports;
using PersonalHub.Core.Vault;

namespace PersonalHub.Tests.Unit;

public class WorkspaceReportTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly Account Main = new(Guid.CreateVersion7(), "Main", AccountKind.Checking);
    private static readonly Project Shed = new(Guid.CreateVersion7(), "Shed");

    private static Transaction Spend(int month, int day, decimal amount, string category = "", TransactionKind kind = TransactionKind.Expense) =>
        new(Guid.CreateVersion7(), new(2026, month, day), "Shop", kind, amount, Main.Id) { Category = category };

    private static WorkspaceReport Report(FinancePeriod period, ProjectsSnapshot? projects = null, VaultSnapshot? vault = null, params Transaction[] transactions) =>
        WorkspaceReport.Create(projects ?? ProjectsSnapshot.Empty, vault ?? new(), new() { Accounts = [Main], Transactions = transactions }, period, Today);

    [Fact]
    public void Adds_up_money_and_leaves_transfers_out()
    {
        var report = Report(FinancePeriod.ThisMonth, null, null,
            Spend(12, 1, 30, "Food"), Spend(12, 2, 10), Spend(12, 3, 500, kind: TransactionKind.Income), Spend(12, 4, 99, kind: TransactionKind.Transfer), Spend(11, 30, 7));

        Assert.Equal((500m, 40m), (report.Income, report.Expenses));
        Assert.Equal(["Food 75%", "No category 25%"], report.Spending.Select(s => $"{s.Title} {s.Note}"));
        Assert.Equal([30m, 10m], report.Biggest.Select(b => b.Transaction.Amount));
    }

    [Theory]
    [InlineData(FinancePeriod.ThisMonth, 5)]
    [InlineData(FinancePeriod.LastMonth, 40)]
    [InlineData(FinancePeriod.LastThreeMonths, 60)]
    [InlineData(FinancePeriod.AllTime, null)]
    public void Compares_with_the_same_stretch_before(FinancePeriod period, int? expected) =>
        Assert.Equal(expected, (int?)Report(period, null, null, Spend(11, 10, 5), Spend(11, 11, 3), Spend(10, 31, 40), Spend(9, 10, 60), Spend(9, 11, 40)).PreviousExpenses);

    [Fact]
    public void Counts_what_was_written_and_what_is_late()
    {
        ProjectTask Task(ProjectTaskStatus status, DateOnly? due) => new(Guid.CreateVersion7(), Shed.Id, "T") { Status = status, Due = due };
        JournalEntry Entry(DateOnly date, Guid? project) => new(Guid.CreateVersion7(), date, "J") { ProjectId = project };
        var projects = new ProjectsSnapshot
        {
            Projects = [Shed],
            Tasks = [Task(ProjectTaskStatus.Done, Today.AddDays(-5)), Task(ProjectTaskStatus.ToDo, Today.AddDays(-1)), Task(ProjectTaskStatus.ToDo, Today), Task(ProjectTaskStatus.ToDo, null)],
            Journal = [Entry(Today, null), Entry(Today, Shed.Id), Entry(Today, Shed.Id), Entry(Today.AddMonths(-2), null)],
        };
        var old = new DateTime(2026, 5, 1);
        var vault = new VaultSnapshot { Documents = [new(Guid.CreateVersion7(), "D") { Created = old, Edited = new(2026, 12, 5) }, new(Guid.CreateVersion7(), "E") { Created = old, Edited = old }] };

        var report = Report(FinancePeriod.ThisMonth, projects, vault);

        Assert.Equal((1, 1, 2, 0, 1), (report.OverdueTasks, report.PersonalEntries, report.ProjectEntries, report.DocumentsAdded, report.DocumentsEdited));
        var line = Assert.Single(report.Projects);
        Assert.Equal((25.0, "1 of 4 tasks done, 1 overdue"), (line.Percent, line.Note));
    }
}
