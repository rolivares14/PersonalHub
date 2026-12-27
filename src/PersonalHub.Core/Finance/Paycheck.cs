namespace PersonalHub.Core.Finance;

public enum PayRepeat { EveryWeek, EveryTwoWeeks, FirstAndFifteenth, FifteenthAndLast, EveryMonth }

/// <summary>Pay that is expected. Estimates never count as income; only recorded transactions do.</summary>
public sealed record Paycheck(Guid Id, string Name, decimal Gross, DateOnly NextDate, Guid AccountId) : IRecord
{
    public PayRepeat Repeat { get; init; }

    /// <summary>In percent of the pay before deductions.</summary>
    public decimal TaxRate { get; init; }

    /// <summary>Retirement and similar, in percent of the pay before deductions.</summary>
    public decimal SavingsRate { get; init; }

    /// <summary>Insurance and other fixed amounts.</summary>
    public decimal OtherDeductions { get; init; }

    /// <summary>The day of the month for monthly pay, so the 31st returns after a short month.</summary>
    public int Day { get; init; } = NextDate.Day;

    public decimal Estimate => Math.Max(0, Math.Round(Gross * (1 - ((TaxRate + SavingsRate) / 100)) - OtherDeductions, 2, MidpointRounding.AwayFromZero));

    public decimal MonthlyEstimate => Estimate * TimesAYear / 12;

    private int TimesAYear => Repeat switch { PayRepeat.EveryWeek => 52, PayRepeat.EveryTwoWeeks => 26, PayRepeat.EveryMonth => 12, _ => 24 };

    public static string RepeatName(PayRepeat repeat) => repeat switch
    {
        PayRepeat.EveryWeek => "Every week",
        PayRepeat.EveryTwoWeeks => "Every two weeks",
        PayRepeat.FirstAndFifteenth => "1st and 15th",
        PayRepeat.FifteenthAndLast => "15th and last day",
        _ => "Every month",
    };

    public Paycheck Next() => this with { NextDate = After(NextDate) };

    public override string ToString() => Name;

    private DateOnly After(DateOnly date)
    {
        var month = new DateOnly(date.Year, date.Month, 1);
        DateOnly OnDay(DateOnly first, int day) => first.AddDays(Math.Min(day, DateTime.DaysInMonth(first.Year, first.Month)) - 1);
        return Repeat switch
        {
            PayRepeat.EveryWeek => date.AddDays(7),
            PayRepeat.EveryTwoWeeks => date.AddDays(14),
            PayRepeat.FirstAndFifteenth => date.Day < 15 ? OnDay(month, 15) : month.AddMonths(1),
            PayRepeat.FifteenthAndLast => date.Day < 15 ? OnDay(month, 15) : date < OnDay(month, 31) ? OnDay(month, 31) : OnDay(month.AddMonths(1), 15),
            _ => OnDay(month.AddMonths(1), Day),
        };
    }
}

/// <summary>Keeps what a paycheck was expected to be next to the income that was recorded for it.</summary>
public sealed record Payday(Guid Id, Guid PaycheckId, Guid TransactionId, decimal Estimate) : IRecord;

/// <summary>A paycheck that came in, against its estimate.</summary>
public sealed record PaydayLine(Transaction Transaction, decimal Estimate)
{
    public decimal Difference => Transaction.Amount - Estimate;

    public override string ToString() => Transaction.Payee;
}
