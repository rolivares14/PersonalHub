using PersonalHub.Core.Calendar;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;

namespace PersonalHub.Tests.Unit;

public class ReminderTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static Reminder On(DateOnly date, ReminderRepeat repeat = ReminderRepeat.Never) => new(Guid.CreateVersion7(), "R", date) { Repeat = repeat };

    [Theory]
    [InlineData(-1, null, true)]
    [InlineData(-1, 23, true)]
    [InlineData(0, null, true)]
    [InlineData(0, 9, true)]
    [InlineData(0, 11, false)]
    [InlineData(1, null, false)]
    public void Is_due_from_its_day_and_time(int days, int? hour, bool expected)
    {
        var reminder = On(Today.AddDays(days)) with { Time = hour is null ? null : new TimeOnly(hour.Value, 0) };
        var now = Today.ToDateTime(new TimeOnly(9, 0));
        Assert.Equal(expected, reminder.IsDue(now));
        Assert.False((reminder with { IsDone = true }).IsDue(now));
    }

    [Theory]
    [InlineData(ReminderRepeat.Daily, "2026-12-20", "2026-12-27")]
    [InlineData(ReminderRepeat.Weekly, "2026-12-10", "2026-12-31")]
    [InlineData(ReminderRepeat.Weekly, "2026-12-28", "2027-01-04")]
    [InlineData(ReminderRepeat.Yearly, "2024-02-29", "2027-02-28")]
    public void Finishing_a_repeating_one_moves_it_past_today(ReminderRepeat repeat, string date, string next)
    {
        var finished = On(DateOnly.Parse(date), repeat).Finish(Today);
        Assert.False(finished.IsDone);
        Assert.Equal(DateOnly.Parse(next), finished.Date);
    }

    [Fact]
    public void Monthly_returns_to_the_31st_after_a_short_month()
    {
        var february = On(new(2027, 1, 31), ReminderRepeat.Monthly).Next()!;
        Assert.Equal((new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31)), (february.Date, february.Next()!.Date));
    }

    [Fact]
    public void One_that_does_not_repeat_is_done() => Assert.True(On(Today).Finish(Today).IsDone);

    [Fact]
    public void Groups_by_when_they_are_due()
    {
        Reminder[] all = [On(Today.AddDays(8)), On(Today.AddDays(7)), On(Today), On(Today.AddDays(-1)), On(Today) with { IsDone = true }];
        Assert.Equal(["Overdue", "Today", "Next 7 days", "Later", "Finished"], ReminderGroup.From(all, Today).Select(g => g.Name));
        Assert.Empty(ReminderGroup.From([], Today));
    }

    [Fact]
    public void Calendar_shows_each_time_a_reminder_repeats()
    {
        var month = new CalendarMonth(Today, Today, DayOfWeek.Sunday, ProjectsSnapshot.Empty, FinanceSnapshot.Empty, [On(new(2026, 12, 10), ReminderRepeat.Weekly)]);
        Assert.Equal([10, 17, 24, 31], month.Days.SelectMany(d => d.Items).Select(i => i.Date.Day));
    }

    [Fact]
    public void Pings_come_once_at_the_set_time_or_at_nine()
    {
        var day = new DateOnly(2027, 3, 1);
        var timed = new Reminder(Guid.NewGuid(), "Timed", day) { Time = new(14, 30) };
        var untimed = new Reminder(Guid.NewGuid(), "Untimed", day);
        var done = new Reminder(Guid.NewGuid(), "Done", day) { IsDone = true };
        Reminder[] all = [timed, untimed, done];

        Assert.Equal([day.ToDateTime(new(9, 0)), day.ToDateTime(new(14, 30))], ReminderPings.Upcoming(all, day.ToDateTime(default), 5));
        Assert.Equal([untimed], ReminderPings.Between(all, day.ToDateTime(default), day.ToDateTime(new(9, 0))));
        Assert.Equal([timed], ReminderPings.Between(all, day.ToDateTime(new(9, 0)), day.ToDateTime(new(14, 30))));
        Assert.Empty(ReminderPings.Between(all, day.ToDateTime(new(14, 30)), day.AddDays(5).ToDateTime(default)));
    }

    [Fact]
    public void A_repeating_reminder_keeps_pinging_but_is_listed_once()
    {
        var day = new DateOnly(2027, 1, 31);
        var monthly = new Reminder(Guid.NewGuid(), "Monthly", day) { Repeat = ReminderRepeat.Monthly };

        Assert.Equal([new(2027, 2, 28, 9, 0, 0), new DateTime(2027, 3, 31, 9, 0, 0)], ReminderPings.Upcoming([monthly], day.ToDateTime(new(9, 0)), 2));
        Assert.Equal([monthly], ReminderPings.Between([monthly], day.ToDateTime(default), new(2027, 6, 1)));
    }
}
