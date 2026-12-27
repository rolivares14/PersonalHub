namespace PersonalHub.Core.Reminders;

/// <summary>When reminders should show up as Windows notifications.</summary>
public static class ReminderPings
{
    /// <summary>Reminders without a time ping at this time on their day.</summary>
    public static readonly TimeOnly DefaultTime = new(9, 0);

    /// <summary>Reminders with a ping after one moment and up to another. Each is listed once, soonest first.</summary>
    public static IReadOnlyList<Reminder> Between(IEnumerable<Reminder> reminders, DateTime after, DateTime until) =>
        reminders.Select(r => (Reminder: r, At: Times(r).SkipWhile(t => t <= after).FirstOrDefault(DateTime.MaxValue)))
            .Where(p => p.At <= until)
            .OrderBy(p => p.At)
            .Select(p => p.Reminder)
            .ToList();

    /// <summary>The next moments at which something pings, soonest first.</summary>
    public static IReadOnlyList<DateTime> Upcoming(IEnumerable<Reminder> reminders, DateTime after, int count) =>
        reminders.SelectMany(r => Times(r).SkipWhile(t => t <= after).Take(count))
            .Distinct()
            .Order()
            .Take(count)
            .ToList();

    /// <summary>One that repeats keeps pinging on each of its days, even when an earlier one was not ticked off.</summary>
    private static IEnumerable<DateTime> Times(Reminder reminder)
    {
        for (var next = reminder.IsDone ? null : reminder; next is not null; next = next.Date.Year < 9000 ? next.Next() : null)
        {
            yield return next.Date.ToDateTime(next.Time ?? DefaultTime);
        }
    }
}
