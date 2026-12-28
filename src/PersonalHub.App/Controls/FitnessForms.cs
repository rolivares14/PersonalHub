using PersonalHub.Core.Fitness;

namespace PersonalHub.App.Controls;

/// <summary>The pop-up forms for fitness, used by the Fitness page and the Dashboard. Each returns whether anything changed.</summary>
internal static class FitnessForms
{
    private const int MostSteps = 200_000;
    private const decimal HeaviestKilograms = 700;

    /// <summary>Changes what was logged on one day. Clearing everything removes the day.</summary>
    public static async Task<bool> EditDayAsync(MainWindow shell, DateOnly date)
    {
        var data = shell.Data.Fitness();
        var day = data.On(date) ?? new(Guid.CreateVersion7(), date);
        var form = new FormDialog(shell, Display.FullDate(date));
        var read = AddFields(form, day, data.Plan.Unit);
        return await SaveAsync(shell, form, () => read(day));
    }

    /// <summary>Logs any day up to today. What is left blank keeps what that day already had.</summary>
    public static async Task<bool> LogAnotherDayAsync(MainWindow shell, DateOnly today)
    {
        var data = shell.Data.Fitness();
        var form = new FormDialog(shell, "Log another day");
        var date = form.AddDate("Date", today.AddDays(-1), required: true);
        var read = AddFields(form, new(Guid.Empty, today), data.Plan.Unit);
        form.AddNote("Anything you leave blank keeps what that day already had.");
        form.AddCheck(() => date() > today ? "The date cannot be after today." : null);
        form.AddCheck(() => read(new(Guid.Empty, today)).IsEmpty ? "Add steps, a weight, or a workout." : null);
        return await SaveAsync(shell, form, () =>
        {
            var saved = data.On(date()!.Value) ?? new(Guid.CreateVersion7(), date()!.Value);
            var typed = read(saved);
            return typed with { Steps = typed.Steps ?? saved.Steps, Weight = typed.Weight ?? saved.Weight, Workout = typed.Workout ?? saved.Workout };
        });
    }

    public static async Task<bool> EditPlanAsync(MainWindow shell)
    {
        var plan = shell.Data.Fitness().Plan;
        decimal? shown = plan.GoalWeight is { } kilograms ? Weights.FromKilograms(kilograms, plan.Unit) : null;
        var form = new FormDialog(shell, "Targets and reminders");
        var steps = form.AddNumber("Steps a day", plan.StepGoal, decimals: 0);
        var workouts = form.AddNumber("Workouts a week", plan.WorkoutsPerWeek, decimals: 0);
        var unit = form.AddChoice("Weight unit", Enum.GetNames<WeightUnit>(), (int)plan.Unit);
        var weight = form.AddNumber("Goal weight (optional)", shown, required: false, decimals: 1);
        var workoutTime = form.AddTime("Remind me to work out at", plan.WorkoutReminder);
        var logTime = form.AddTime("Remind me to log my steps at", plan.LogReminder);
        form.AddNote("Clear a time to turn that reminder off. Each one stays quiet once you have done the thing, and the workout one stops when you reach the week's target.");
        form.AddCheck(() => steps() > MostSteps ? $"Steps a day can be up to {MostSteps:N0}." : null);
        form.AddCheck(() => workouts() > 7 ? "Workouts a week can be up to 7, one for each day." : null);

        // Switching the unit alone keeps the same goal instead of turning 170 pounds into 170 kilograms.
        decimal? Goal() => weight() == shown ? plan.GoalWeight : weight() is { } typed ? Weights.ToKilograms(typed, (WeightUnit)unit()) : null;
        form.AddCheck(() => Goal() > HeaviestKilograms ? "That goal weight is too large." : null);
        return await form.EditAsync(plan, () => plan with
        {
            StepGoal = (int)steps()!.Value,
            WorkoutsPerWeek = (int)workouts()!.Value,
            Unit = (WeightUnit)unit(),
            GoalWeight = Goal(),
            WorkoutReminder = workoutTime(),
            LogReminder = logTime(),
        }, "");
    }

    /// <summary>Saves the day, or removes it when there is nothing left on it.</summary>
    public static void Save(MainWindow shell, FitnessDay day)
    {
        if (day.IsEmpty) shell.Data.Delete(day);
        else shell.Data.Save(day);
    }

    /// <summary>These forms have no Delete button, so the record they are given does not matter.</summary>
    private static Task<bool> SaveAsync(MainWindow shell, FormDialog form, Func<FitnessDay> edited) =>
        form.EditAsync(FitnessPlan.Default, () => Save(shell, edited()), "");

    private static Func<FitnessDay, FitnessDay> AddFields(FormDialog form, FitnessDay day, WeightUnit unit)
    {
        decimal? shown = day.Weight is { } kilograms ? Weights.FromKilograms(kilograms, unit) : null;
        var steps = form.AddNumber("Steps", day.Steps, required: false, decimals: 0, allowZero: true);
        var weight = form.AddNumber($"Weight ({Weights.Symbol(unit)})", shown, required: false, decimals: 1);
        var kinds = form.AddChecks("Workout", [("Weights", day.HasWeights), ("Cardio", day.HasCardio)]);
        form.AddCheck(() => steps() > MostSteps ? $"Steps can be up to {MostSteps:N0}." : null);
        form.AddCheck(() => weight() is { } typed && Weights.ToKilograms(typed, unit) > HeaviestKilograms ? "That weight is too large." : null);
        return target => target with
        {
            Steps = (int?)steps(),
            Weight = weight() == shown ? day.Weight : weight() is { } typed ? Weights.ToKilograms(typed, unit) : null,
            Workout = FitnessDay.KindOf(kinds().Contains(0), kinds().Contains(1)),
        };
    }
}
