using PersonalHub.Core.Reminders;

namespace PersonalHub.Core.Fitness;

public enum FitnessMeasure { Steps, Weight, Workouts }

public enum HistorySpan { Day, Week, Month, Year }

/// <summary>
/// One bar or point of the history. Steps and weight are the average of the days logged in it, workouts are the number of them.
/// Value is null when nothing was logged.
/// </summary>
public sealed record HistoryPoint(DateOnly From, double? Value, string Detail);

/// <summary>Everything logged, and what it adds up to.</summary>
public sealed record FitnessSnapshot
{
    private const int DaysPlanned = 7;

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<FitnessDay> Days { get; init; } = [];
    public FitnessPlan Plan { get; init; } = FitnessPlan.Default;

    public FitnessDay? On(DateOnly date) => Days.FirstOrDefault(d => d.Date == date);

    public int StepsOn(DateOnly date) => On(date)?.Steps ?? 0;

    public double StepPercent(DateOnly date) => 100.0 * StepsOn(date) / Plan.StepGoal;

    public decimal? FirstWeight => Days.FirstOrDefault(d => d.Weight is not null)?.Weight;

    public decimal? LatestWeight => Days.LastOrDefault(d => d.Weight is not null)?.Weight;

    /// <summary>How far the latest weight is from the first one toward the goal, 0 to 100. Null without a goal or a weight.</summary>
    public double? WeightPercent
    {
        get
        {
            if (Plan.GoalWeight is not { } goal || FirstWeight is not { } first || LatestWeight is not { } latest) return null;
            if (first == goal) return latest == goal ? 100 : 0;
            return (double)Math.Clamp(100 * (latest - first) / (goal - first), 0, 100);
        }
    }

    public int WorkoutsInWeekOf(DateOnly date, DayOfWeek firstDay)
    {
        var start = StartOf(date, HistorySpan.Week, firstDay);
        return Days.Count(d => d.Workout is not null && d.Date >= start && d.Date < start.AddDays(7));
    }

    public DateOnly? FirstTracked(FitnessMeasure measure) => Days.FirstOrDefault(d => Has(d, measure))?.Date;

    /// <summary>From the first day this was tracked up to today, oldest first, with the gaps left in.</summary>
    public IReadOnlyList<HistoryPoint> History(FitnessMeasure measure, HistorySpan span, DateOnly today, DayOfWeek firstDay)
    {
        var tracked = Days.Where(d => d.Date <= today && Has(d, measure)).ToList();
        if (tracked.Count == 0) return [];

        var groups = tracked.ToLookup(d => StartOf(d.Date, span, firstDay));
        var points = new List<HistoryPoint>();
        for (var from = StartOf(tracked[0].Date, span, firstDay); from <= today; from = After(from, span))
        {
            points.Add(Point(from, groups[from].ToList(), measure, span));
        }

        return points;
    }

    /// <summary>
    /// Reminders for today and the coming days. Today's log reminder goes away once steps are logged,
    /// and the workout one once there was a workout that day or enough of them that week.
    /// </summary>
    public IReadOnlyList<Reminder> Reminders(DateOnly today, DayOfWeek firstDay)
    {
        var reminders = new List<Reminder>();
        foreach (var date in Enumerable.Range(0, DaysPlanned).Select(today.AddDays))
        {
            if (Plan.WorkoutReminder is { } workout && On(date)?.Workout is null && WorkoutsInWeekOf(date, firstDay) is var done && done < Plan.WorkoutsPerWeek)
            {
                reminders.Add(new(Guid.Empty, "Time to work out", date) { Time = workout, Note = $"{done} of {Plan.WorkoutsPerWeek} workouts done this week." });
            }

            if (Plan.LogReminder is { } log && On(date)?.Steps is null)
            {
                reminders.Add(new(Guid.Empty, "Log your day", date) { Time = log, Note = "Add today's steps, and your weight or workout if you have one." });
            }
        }

        return reminders;
    }

    public static DateOnly StartOf(DateOnly date, HistorySpan span, DayOfWeek firstDay) => span switch
    {
        HistorySpan.Week => date.AddDays(-(((int)date.DayOfWeek - (int)firstDay + 7) % 7)),
        HistorySpan.Month => new(date.Year, date.Month, 1),
        HistorySpan.Year => new(date.Year, 1, 1),
        _ => date,
    };

    private static bool Has(FitnessDay day, FitnessMeasure measure) => measure switch
    {
        FitnessMeasure.Steps => day.Steps is not null,
        FitnessMeasure.Weight => day.Weight is not null,
        _ => day.Workout is not null,
    };

    private static DateOnly After(DateOnly from, HistorySpan span) => span switch
    {
        HistorySpan.Week => from.AddDays(7),
        HistorySpan.Month => from.AddMonths(1),
        HistorySpan.Year => from.AddYears(1),
        _ => from.AddDays(1),
    };

    private HistoryPoint Point(DateOnly from, List<FitnessDay> days, FitnessMeasure measure, HistorySpan span)
    {
        if (measure == FitnessMeasure.Workouts)
        {
            var kinds = days.GroupBy(d => d.Workout!.Value).OrderBy(g => g.Key)
                .Select(g => span == HistorySpan.Day ? KindName(g.Key) : $"{g.Count()} {KindName(g.Key).ToLowerInvariant()}");
            return new(from, days.Count, days.Count == 0 ? "No workout"
                : span == HistorySpan.Day ? kinds.First()
                : $"{days.Count} {(days.Count == 1 ? "workout" : "workouts")}: {string.Join(", ", kinds)}");
        }

        if (days.Count == 0) return new(from, null, "Nothing logged");
        var average = span == HistorySpan.Day ? "" : "Average ";
        if (measure == FitnessMeasure.Steps)
        {
            var steps = days.Average(d => d.Steps!.Value);
            var total = span == HistorySpan.Day ? "" : $" a day, {days.Sum(d => (long)d.Steps!.Value):N0} in total";
            return new(from, steps, $"{average}{steps:N0} steps{total}");
        }

        var weight = days.Average(d => d.Weight!.Value);
        return new(from, (double)Weights.FromKilograms(weight, Plan.Unit), $"{average}{Weights.Text(weight, Plan.Unit)}");
    }

    public static string KindName(WorkoutKind kind) => kind == WorkoutKind.Both ? "Weights and cardio" : kind.ToString();
}
