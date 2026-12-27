namespace PersonalHub.Core.Reminders;

public enum ReminderRepeat { Never, Daily, Weekly, Monthly, Yearly }

/// <summary>Something to be reminded of on a day, and from a time on that day if one is set.</summary>
public sealed record Reminder(Guid Id, string Title, DateOnly Date) : IRecord
{
    public TimeOnly? Time { get; init; }
    public string Note { get; init; } = "";
    public ReminderRepeat Repeat { get; init; }
    public bool IsDone { get; init; }

    /// <summary>The day of the month it is meant to fall on, so one set for the 31st returns to the 31st after February.</summary>
    public int Day { get; init; } = Date.Day;

    public bool IsDue(DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        return !IsDone && (Date < today || (Date == today && (Time is null || Time <= TimeOnly.FromDateTime(now))));
    }

    /// <summary>The one after this, or null when it does not repeat.</summary>
    public Reminder? Next() => Repeat switch
    {
        ReminderRepeat.Daily => this with { Date = Date.AddDays(1) },
        ReminderRepeat.Weekly => this with { Date = Date.AddDays(7) },
        ReminderRepeat.Monthly => this with { Date = OnDay(Date.AddMonths(1)) },
        ReminderRepeat.Yearly => this with { Date = OnDay(Date.AddYears(1)) },
        _ => null,
    };

    /// <summary>Ticked off. One that repeats moves to its next date after today instead of being finished.</summary>
    public Reminder Finish(DateOnly today)
    {
        var next = Next();
        while (next is not null && next.Date <= today) next = next.Next();
        return next ?? this with { IsDone = true };
    }

    public override string ToString() => Title;

    private DateOnly OnDay(DateOnly month) =>
        new(month.Year, month.Month, Math.Min(Day, DateTime.DaysInMonth(month.Year, month.Month)));
}

public sealed class ReminderGroup(string name, IEnumerable<Reminder> reminders) : List<Reminder>(reminders)
{
    private const int FinishedShown = 20;

    public string Name { get; } = name;

    /// <summary>Soonest first under Overdue, Today, Next 7 days and Later, then the latest finished ones. Empty groups are left out.</summary>
    public static IReadOnlyList<ReminderGroup> From(IReadOnlyList<Reminder> reminders, DateOnly today)
    {
        var open = reminders.Where(r => !r.IsDone).OrderBy(r => r.Date).ThenBy(r => r.Time ?? TimeOnly.MinValue).ToList();
        var week = today.AddDays(7);
        ReminderGroup[] groups =
        [
            new("Overdue", open.Where(r => r.Date < today)),
            new("Today", open.Where(r => r.Date == today)),
            new("Next 7 days", open.Where(r => r.Date > today && r.Date <= week)),
            new("Later", open.Where(r => r.Date > week)),
            new("Finished", reminders.Where(r => r.IsDone).OrderByDescending(r => r.Date).Take(FinishedShown)),
        ];
        return groups.Where(g => g.Count > 0).ToList();
    }
}
