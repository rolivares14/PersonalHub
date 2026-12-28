using PersonalHub.Core.Fitness;

namespace PersonalHub.Tests.Unit;

public class FitnessTests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 30);

    private static FitnessDay Day(int offset, int? steps = null, WorkoutKind? workout = null, decimal? weight = null) =>
        new(Guid.NewGuid(), Wednesday.AddDays(offset)) { Steps = steps, Workout = workout, Weight = weight };

    private static FitnessSnapshot With(params FitnessDay[] days) =>
        new() { Days = days.OrderBy(d => d.Date).ToList(), Plan = new(FitnessPlan.OnlyId) { Unit = WeightUnit.Kilograms } };

    [Fact]
    public void History_starts_at_the_first_tracked_day_and_keeps_gaps()
    {
        var data = With(Day(-10, weight: 80m), Day(-3, steps: 4_000), Day(-1, steps: 8_000));
        Assert.Equal([4_000, null, 8_000, null], data.History(FitnessMeasure.Steps, HistorySpan.Day, Wednesday, DayOfWeek.Sunday).Select(p => p.Value));
        Assert.Equal([4_000, 8_000], data.History(FitnessMeasure.Steps, HistorySpan.Week, Wednesday, DayOfWeek.Monday).Select(p => p.Value));
        Assert.Equal([6_000], data.History(FitnessMeasure.Steps, HistorySpan.Month, Wednesday, DayOfWeek.Sunday).Select(p => p.Value));
        Assert.Equal([6_000], data.History(FitnessMeasure.Steps, HistorySpan.Year, Wednesday, DayOfWeek.Sunday).Select(p => p.Value));
        Assert.Empty(data.History(FitnessMeasure.Workouts, HistorySpan.Day, Wednesday, DayOfWeek.Sunday));
    }

    [Fact]
    public void Every_kind_counts_as_one_workout()
    {
        var data = With(Day(-2, workout: WorkoutKind.Weights), Day(-1, workout: WorkoutKind.Cardio), Day(0, workout: WorkoutKind.Both), Day(-3, workout: WorkoutKind.Both));
        Assert.Equal(3, data.WorkoutsInWeekOf(Wednesday, DayOfWeek.Monday));
        Assert.Equal(4, data.WorkoutsInWeekOf(Wednesday, DayOfWeek.Sunday));
    }

    [Theory]
    [InlineData(90, 85, 80, 50)]
    [InlineData(60, 63, 66, 50)]
    [InlineData(90, 95, 80, 0)]
    [InlineData(90, 78, 80, 100)]
    public void Weight_progress_runs_from_the_first_weight_to_the_goal(int first, int latest, int goal, double percent)
    {
        var data = With(Day(-5, weight: first), Day(0, weight: latest));
        Assert.Null(data.WeightPercent);
        Assert.Equal(percent, (data with { Plan = data.Plan with { GoalWeight = goal } }).WeightPercent);
    }

    [Fact]
    public void Reminders_stop_once_the_thing_is_done()
    {
        int Count(FitnessSnapshot data, string title) => data.Reminders(Wednesday, DayOfWeek.Monday).Count(r => r.Title == title);
        Assert.Equal((7, 7), (Count(With(), "Log your day"), Count(With(), "Time to work out")));
        Assert.Equal(6, Count(With(Day(0, steps: 1)), "Log your day"));
        Assert.Equal(6, Count(With(Day(0, workout: WorkoutKind.Cardio)), "Time to work out"));

        // The target of 3 is met, so the next one is on Monday.
        var met = With(Day(-2, workout: WorkoutKind.Both), Day(-1, workout: WorkoutKind.Both), Day(0, workout: WorkoutKind.Both));
        Assert.Equal(Wednesday.AddDays(5), met.Reminders(Wednesday, DayOfWeek.Monday).First(r => r.Title == "Time to work out").Date);

        var off = With() with { Plan = With().Plan with { LogReminder = null, WorkoutReminder = null } };
        Assert.Empty(off.Reminders(Wednesday, DayOfWeek.Monday));
    }

    [Theory]
    [InlineData(WeightUnit.Pounds)]
    [InlineData(WeightUnit.Kilograms)]
    public void A_weight_shows_as_it_was_typed(WeightUnit unit)
    {
        for (var weight = 80m; weight < 300; weight += 0.1m) Assert.Equal(weight, Weights.FromKilograms(Weights.ToKilograms(weight, unit), unit));
    }
}
