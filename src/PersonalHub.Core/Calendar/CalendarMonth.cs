using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;

namespace PersonalHub.Core.Calendar;

/// <summary>Something that falls on a day. Glyph is a Segoe Fluent Icons character.</summary>
public sealed record CalendarItem(IRecord Record, DateOnly Date, string Title, string Detail, string Glyph, bool IsDone = false)
{
    public override string ToString() => Title;
}

public sealed record CalendarDay(DateOnly Date, bool IsInMonth, bool IsToday, IReadOnlyList<CalendarItem> Items)
{
    /// <summary>What fits in a day's square. A last line that would only say "1 more" shows the item instead.</summary>
    private const int Lines = 3;

    public IReadOnlyList<CalendarItem> Shown => Items.Count <= Lines ? Items : Items.Take(Lines - 1).ToList();
    public string More => Items.Count <= Lines ? "" : $"{Items.Count - Lines + 1} more";
    public string CountText => Items.Count == 0 ? "" : Items.Count.ToString();

    public override string ToString() =>
        $"{Date:dddd, MMMM d}{(IsToday ? ", today" : "")}{(Items.Count == 0 ? "" : Items.Count == 1 ? ", 1 item" : $", {Items.Count} items")}";
}

/// <summary>The full weeks that cover one month, with what falls on each day.</summary>
public sealed class CalendarMonth
{
    public CalendarMonth(DateOnly month, DateOnly today, DayOfWeek firstDay, ProjectsSnapshot projects, FinanceSnapshot finance, IReadOnlyList<Reminder> reminders)
    {
        Month = new DateOnly(month.Year, month.Month, 1);
        var from = Month.AddDays(-(((int)Month.DayOfWeek - (int)firstDay + 7) % 7));
        var last = Month.AddMonths(1).AddDays(-1);
        var days = ((last.DayNumber - from.DayNumber) / 7 + 1) * 7;
        var items = Items(projects, finance, reminders, from, from.AddDays(days - 1)).ToLookup(i => i.Date);
        Days = Enumerable.Range(0, days)
            .Select(from.AddDays)
            .Select(d => new CalendarDay(d, d.Month == Month.Month, d == today, items[d].OrderBy(i => i.IsDone).ToList()))
            .ToList();
    }

    public DateOnly Month { get; }
    public IReadOnlyList<CalendarDay> Days { get; }

    private static IEnumerable<CalendarItem> Items(ProjectsSnapshot projects, FinanceSnapshot finance, IReadOnlyList<Reminder> reminders, DateOnly from, DateOnly to)
    {
        bool Shows(DateOnly? date) => date >= from && date <= to;

        foreach (var p in projects.Projects.Where(p => Shows(p.Due)))
        {
            yield return new(p, p.Due!.Value, p.Name, "Project due", "\uE9D5", p.Status == ProjectStatus.Completed);
        }

        foreach (var m in projects.Milestones.Where(m => Shows(m.Due)))
        {
            yield return new(m, m.Due!.Value, m.Name, Join("Milestone", projects.ProjectName(m.ProjectId)), "\uE7C1");
        }

        foreach (var t in projects.Tasks.Where(t => Shows(t.Due)))
        {
            var done = t.Status == ProjectTaskStatus.Done;
            yield return new(t, t.Due!.Value, t.Title, Join(done ? "Task done" : "Task due", projects.ProjectName(t.ProjectId)), done ? "\uE73A" : "\uE739", done);
        }

        foreach (var reminder in reminders)
        {
            for (var r = reminder; r is not null && r.Date <= to; r = r.Next())
            {
                if (Shows(r.Date)) yield return new(reminder, r.Date, r.Title, Join("Reminder", r.Time?.ToString("t") ?? ""), "\uE916", r.IsDone);
            }
        }

        foreach (var paycheck in finance.Paychecks)
        {
            for (var p = paycheck; p.NextDate <= to; p = p.Next())
            {
                if (Shows(p.NextDate)) yield return new(paycheck, p.NextDate, p.Name, Join("Payday", $"about {p.Estimate:C2}"), "\uE8C7");
            }
        }

        foreach (var bill in finance.Bills)
        {
            // A repeating bill also shows on the later days it is expected.
            for (var b = bill; b is not null && b.Due <= to; b = b.Next())
            {
                if (Shows(b.Due)) yield return new(bill, b.Due, b.Name, Join(b.Due == bill.Due ? "Bill due" : "Upcoming bill", $"{b.Amount:C2}"), "\uE8C7");
            }
        }
    }

    private static string Join(string kind, string detail) => detail.Length == 0 ? kind : $"{kind} \u00B7 {detail}";
}
