using PersonalHub.Core.Calendar;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;

namespace PersonalHub.Tests.Unit;

public class CalendarMonthTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);
    private static readonly Project Shed = new(Guid.CreateVersion7(), "Shed") { Due = new(2026, 12, 31) };

    private static CalendarMonth Show(DateOnly month, ProjectsSnapshot? projects = null, FinanceSnapshot? finance = null, DayOfWeek firstDay = DayOfWeek.Sunday) =>
        new(month, Today, firstDay, projects ?? ProjectsSnapshot.Empty, finance ?? FinanceSnapshot.Empty, []);

    private static ProjectTask Task(string title, DateOnly? due, ProjectTaskStatus status = ProjectTaskStatus.ToDo) =>
        new(Guid.CreateVersion7(), Shed.Id, title) { Due = due, Status = status };

    private static IEnumerable<string> Titles(CalendarMonth month, DateOnly date) => month.Days.Single(d => d.Date == date).Items.Select(i => i.Title);

    [Theory]
    [InlineData(2026, 12, DayOfWeek.Sunday, "2026-11-29", 35)]
    [InlineData(2026, 12, DayOfWeek.Monday, "2026-11-30", 35)]
    [InlineData(2026, 2, DayOfWeek.Sunday, "2026-02-01", 28)]
    [InlineData(2026, 8, DayOfWeek.Sunday, "2026-07-26", 42)]
    public void Shows_full_weeks_around_the_month(int year, int month, DayOfWeek firstDay, string first, int count)
    {
        var days = Show(new(year, month, 15), firstDay: firstDay).Days;
        Assert.Equal(DateOnly.Parse(first), days[0].Date);
        Assert.Equal(count, days.Count);
        Assert.Equal(DateTime.DaysInMonth(year, month), days.Count(d => d.IsInMonth));
    }

    [Fact]
    public void Dated_records_fall_on_their_day()
    {
        var projects = new ProjectsSnapshot
        {
            Projects = [Shed],
            Milestones = [new(Guid.CreateVersion7(), Shed.Id, "Roof on", new(2026, 12, 31))],
            Tasks = [Task("Cut wood", new(2026, 12, 31), ProjectTaskStatus.Done), Task("Paint", new(2026, 12, 31)), Task("Someday", null), Task("Later", new(2027, 3, 1))],
        };
        var month = Show(Today, projects);

        Assert.Equal(["Shed", "Roof on", "Paint", "Cut wood"], Titles(month, new(2026, 12, 31)));
        Assert.Equal(4, month.Days.Sum(d => d.Items.Count));
        Assert.Equal(Today, month.Days.Single(d => d.IsToday).Date);
    }

    [Fact]
    public void Repeating_bills_show_on_later_days_but_open_the_saved_bill()
    {
        var bill = new Bill(Guid.CreateVersion7(), "Rent", 900, new(2026, 12, 31), Guid.Empty) { Repeat = Repeat.Monthly };
        var once = new Bill(Guid.CreateVersion7(), "Deposit", 50, new(2026, 12, 30), Guid.Empty);
        var finance = new FinanceSnapshot { Bills = [bill, once] };

        Assert.Empty(Show(new(2026, 10, 1), finance: finance).Days.SelectMany(d => d.Items));
        Assert.Equal(["Deposit", "Rent"], Show(Today, finance: finance).Days.SelectMany(d => d.Items).Select(i => i.Title));
        var february = Assert.Single(Show(new(2027, 2, 1), finance: finance).Days.SelectMany(d => d.Items), i => i.Date.Month == 2);
        Assert.Equal(new DateOnly(2027, 2, 28), february.Date);
        Assert.Same(bill, february.Record);
        Assert.StartsWith("Upcoming bill", february.Detail);
    }

    [Theory]
    [InlineData(3, 3, "")]
    [InlineData(4, 2, "2 more")]
    public void A_full_day_says_how_many_more(int count, int shown, string more)
    {
        var tasks = Enumerable.Range(1, count).Select(i => Task($"Task {i}", Today)).ToList();
        var day = Show(Today, new() { Projects = [Shed], Tasks = tasks }).Days.Single(d => d.IsToday);
        Assert.Equal((shown, more), (day.Shown.Count, day.More));
        Assert.EndsWith($"today, {count} items", day.ToString());
    }
}
