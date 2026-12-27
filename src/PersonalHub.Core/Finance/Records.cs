namespace PersonalHub.Core.Finance;

public enum AccountKind { Checking, Savings, Investment, CreditCard, Loan }

/// <summary>Transfers move money between your own accounts, so they are never income or expense.</summary>
public enum TransactionKind { Income, Expense, Transfer }

public enum Repeat { Never, Weekly, Monthly, Yearly }

/// <summary>Opening is the balance before any recorded transactions. It is negative for money you owe.</summary>
public sealed record Account(Guid Id, string Name, AccountKind Kind) : IRecord
{
    public decimal Opening { get; init; }

    /// <summary>Yearly interest rate in percent, for cards and loans.</summary>
    public decimal? Rate { get; init; }

    /// <summary>The amount first borrowed, for loans.</summary>
    public decimal? Borrowed { get; init; }

    public bool IsDebt => Kind is AccountKind.CreditCard or AccountKind.Loan;

    public static string KindName(AccountKind kind) => kind == AccountKind.CreditCard ? "Credit card" : kind.ToString();
}

/// <summary>Amount is always positive; Kind says which way it moved. ToAccountId is only set for transfers.</summary>
public sealed record Transaction(Guid Id, DateOnly Date, string Payee, TransactionKind Kind, decimal Amount, Guid AccountId) : IRecord
{
    /// <summary>Empty for transfers, and for a purchase that is split.</summary>
    public string Category { get; init; } = "";
    public Guid? ToAccountId { get; init; }

    /// <summary>The categories of a purchase that has more than one. The amounts add up to the whole.</summary>
    public IReadOnlyList<CategoryPart> Splits { get; init; } = [];

    /// <summary>What was spent on each category, whether or not it is split.</summary>
    public IReadOnlyList<CategoryPart> Parts => Splits.Count > 0 ? Splits : [new(Category, Amount)];
}

public sealed record CategoryPart(string Category, decimal Amount);

/// <summary>A monthly limit for one category.</summary>
public sealed record Budget(Guid Id, string Category, decimal Limit) : IRecord;

/// <summary>ToAccountId is set when paying the bill moves money to your own card or loan.</summary>
public sealed record Bill(Guid Id, string Name, decimal Amount, DateOnly Due, Guid AccountId) : IRecord
{
    public string Category { get; init; } = "";
    public Guid? ToAccountId { get; init; }
    public Repeat Repeat { get; init; }

    /// <summary>The day of the month it is meant to fall on, so a bill due on the 31st returns to the 31st after February.</summary>
    public int Day { get; init; } = Due.Day;

    /// <summary>The bill after this one is paid, or null when it does not repeat.</summary>
    public Bill? Next() => Repeat switch
    {
        Repeat.Weekly => this with { Due = Due.AddDays(7) },
        Repeat.Monthly => this with { Due = OnDay(Due.AddMonths(1)) },
        Repeat.Yearly => this with { Due = OnDay(Due.AddYears(1)) },
        _ => null,
    };

    public Transaction Payment(Guid id, DateOnly date) =>
        new(id, date, Name, ToAccountId is null ? TransactionKind.Expense : TransactionKind.Transfer, Amount, AccountId)
        {
            Category = ToAccountId is null ? Category : "",
            ToAccountId = ToAccountId,
        };

    public override string ToString() => Name;

    private DateOnly OnDay(DateOnly month) =>
        new(month.Year, month.Month, Math.Min(Day, DateTime.DaysInMonth(month.Year, month.Month)));
}

/// <summary>Saved is what was there before any recorded set-asides. <see cref="FinanceSnapshot.SavedFor"/> gives the total.</summary>
public sealed record SavingsGoal(Guid Id, string Name, decimal Saved, decimal Target) : IRecord
{
    /// <summary>How much of each income to set aside, in percent, or null for none.</summary>
    public decimal? Share { get; init; }

    public double Percent => FinanceSnapshot.PercentOf(Saved, Target);
}

/// <summary>Money put toward a goal, or taken out when negative. It only labels money: account balances do not change.</summary>
public sealed record SetAside(Guid Id, Guid GoalId, DateOnly Date, decimal Amount) : IRecord
{
    /// <summary>The income it came from, if any. Deleting that income deletes this too.</summary>
    public Guid? TransactionId { get; init; }
}

/// <summary>Units and Price are what is owned now and the latest known price.</summary>
public sealed record Holding(Guid Id, Guid AccountId, string Name, decimal Units, decimal Price) : IRecord
{
    public decimal Value => Units * Price;

    public override string ToString() => Name;
}

public sealed record DatedAmount(DateOnly Date, decimal Amount);
