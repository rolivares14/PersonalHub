using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;

namespace PersonalHub.Tests.Unit;

public class DashboardTests
{
    private static readonly DateOnly Today = new(2026, 3, 1);

    [Fact]
    public void Empty_dashboard_has_no_totals_or_comparison()
    {
        var empty = DashboardSnapshot.Empty;
        Assert.Equal(0m, empty.NetWorth);
        Assert.Equal(0m, empty.TotalSpending);
        Assert.Null(empty.SpendingChange);
        Assert.Empty(empty.CumulativeSpending());
    }

    [Fact]
    public void Net_worth_subtracts_debts()
    {
        var snapshot = new DashboardSnapshot { Accounts = [new("a", "", 100m), new("b", "", -30m)] };
        Assert.Equal(70m, snapshot.NetWorth);
    }

    [Fact]
    public void Focus_and_reminders_cover_the_right_days()
    {
        var active = new Project(Guid.CreateVersion7(), "p");
        var paused = new Project(Guid.CreateVersion7(), "q") { Status = ProjectStatus.OnHold };
        ProjectTask Due(string title, int days, bool done = false, Project? project = null) =>
            new(Guid.CreateVersion7(), (project ?? active).Id, title)
            {
                Due = Today.AddDays(days),
                Status = done ? ProjectTaskStatus.Done : ProjectTaskStatus.ToDo,
            };
        var projects = new ProjectsSnapshot
        {
            Projects = [active, paused],
            Tasks = [Due("later", 7), Due("soon", 6), Due("overdue", -20), Due("done", -2, true), Due("old", -9, true), Due("paused", 1, false, paused)],
            Milestones = [new(Guid.CreateVersion7(), active.Id, "stage", Today.AddDays(3)), new(Guid.CreateVersion7(), active.Id, "past", Today.AddDays(-1))],
        };
        var finance = new FinanceSnapshot { Bills = [new(Guid.CreateVersion7(), "power", 1m, Today.AddDays(2), Guid.Empty)] };

        var dashboard = DashboardSnapshot.From(projects, finance, [], 4, Today);

        Assert.Equal(["overdue", "done", "soon"], dashboard.Focus.Select(f => f.Title));
        Assert.Equal(["power due", "stage"], dashboard.ComingUp.Select(r => r.Title));
        Assert.Equal((1, 4), (dashboard.ActiveProjects, dashboard.Documents));
        Assert.Empty(dashboard.Spending);
    }

    [Fact]
    public void Ticking_a_task_updates_progress()
    {
        var list = new FocusList([new(Guid.Empty, "a", true), new(Guid.Empty, "b", false)]);
        var raised = 0;
        list.PropertyChanged += (_, _) => raised++;

        list.Items[1].IsDone = true;

        Assert.Equal((1, 100.0, "2 of 2 completed"), (raised, list.Percent, list.Summary));
    }

    [Theory]
    [InlineData(50, 200, 25)]
    [InlineData(300, 200, 100)]
    [InlineData(50, 0, 0)]
    public void Savings_percent_stays_in_range(int saved, int target, double expected) =>
        Assert.Equal(expected, new SavingsGoal(Guid.Empty, "g", saved, target).Percent);

    [Theory]
    [InlineData(4, "Good evening")]
    [InlineData(5, "Good morning")]
    [InlineData(12, "Good afternoon")]
    [InlineData(17, "Good evening")]
    public void Greeting_follows_the_clock(int hour, string expected) =>
        Assert.Equal(expected, Greeting.For(new TimeOnly(hour, 0)));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1000, 1000)]
    [InlineData(1260, 2000)]
    [InlineData(850, 1000)]
    public void Axis_top_is_a_round_number(double value, double expected) =>
        Assert.Equal(expected, ChartScale.NiceCeiling(value), 6);
}
