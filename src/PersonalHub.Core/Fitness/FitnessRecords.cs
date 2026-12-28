using System.Globalization;

namespace PersonalHub.Core.Fitness;

public enum WorkoutKind { Weights, Cardio, Both }

public enum WeightUnit { Pounds, Kilograms }

/// <summary>What was logged for one day. Anything left out is null. There is one of these per date.</summary>
public sealed record FitnessDay(Guid Id, DateOnly Date) : IRecord
{
    public int? Steps { get; init; }

    /// <summary>Always in kilograms, whatever unit is on screen.</summary>
    public decimal? Weight { get; init; }

    public WorkoutKind? Workout { get; init; }

    public bool IsEmpty => Steps is null && Weight is null && Workout is null;

    public bool HasWeights => Workout is WorkoutKind.Weights or WorkoutKind.Both;

    public bool HasCardio => Workout is WorkoutKind.Cardio or WorkoutKind.Both;

    public static WorkoutKind? KindOf(bool weights, bool cardio) => (weights, cardio) switch
    {
        (true, true) => WorkoutKind.Both,
        (true, false) => WorkoutKind.Weights,
        (false, true) => WorkoutKind.Cardio,
        _ => null,
    };
}

/// <summary>The targets and reminder times. There is only one, under a fixed ID.</summary>
public sealed record FitnessPlan(Guid Id) : IRecord
{
    public static readonly Guid OnlyId = new("5f17e550-0000-7000-8000-000000000001");

    public int StepGoal { get; init; } = 10_000;
    public int WorkoutsPerWeek { get; init; } = 3;

    /// <summary>In kilograms.</summary>
    public decimal? GoalWeight { get; init; }
    public WeightUnit Unit { get; init; }

    /// <summary>When to be reminded on days with no steps logged yet. Null turns it off.</summary>
    public TimeOnly? LogReminder { get; init; } = new(20, 0);

    /// <summary>When to be reminded to work out, until the week's target is met. Null turns it off.</summary>
    public TimeOnly? WorkoutReminder { get; init; } = new(17, 0);

    /// <summary>What applies until the user changes something.</summary>
    public static FitnessPlan Default => new(OnlyId) { Unit = RegionInfo.CurrentRegion.IsMetric ? WeightUnit.Kilograms : WeightUnit.Pounds };
}

public static class Weights
{
    private const decimal PoundsPerKilogram = 2.2046226218m;

    public static string Symbol(WeightUnit unit) => unit == WeightUnit.Pounds ? "lb" : "kg";

    public static decimal FromKilograms(decimal weight, WeightUnit unit) =>
        Math.Round(unit == WeightUnit.Pounds ? weight * PoundsPerKilogram : weight, 1, MidpointRounding.AwayFromZero);

    public static decimal ToKilograms(decimal weight, WeightUnit unit) =>
        unit == WeightUnit.Pounds ? Math.Round(weight / PoundsPerKilogram, 6) : weight;

    public static string Text(decimal kilograms, WeightUnit unit) => $"{FromKilograms(kilograms, unit):0.#} {Symbol(unit)}";
}
