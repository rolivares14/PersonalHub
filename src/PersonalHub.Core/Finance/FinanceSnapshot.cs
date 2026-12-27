namespace PersonalHub.Core.Finance;

public enum FinancePeriod { ThisMonth, LastMonth, LastThreeMonths, AllTime }

public sealed record MonthlyFlow(DateOnly Month, decimal Income, decimal Expenses)
{
    public decimal Net => Income - Expenses;
}

/// <summary>Slot is the category's fixed chart color, so a category keeps its color in every period.</summary>
public sealed record CategorySpending(string Category, decimal Amount, double Share, int Slot);

/// <summary>A labelled progress bar row for the record it describes. Percent is clamped to 0-100 for drawing.</summary>
public sealed record ProgressLine(IRecord Record, string Title, string Detail, double Percent, string Note, bool IsOver = false)
{
    public override string ToString() => Title;
}

public sealed record AccountLine(Account Account, decimal Balance)
{
    /// <summary>When the account last matched a statement.</summary>
    public DateOnly? Checked { get; init; }

    /// <summary>The balance of an account with holdings follows prices, so there is nothing to match.</summary>
    public bool CanCheck { get; init; }

    public decimal Owed => -Balance;

    public override string ToString() => Account.Name;
}

/// <summary>A set-aside with the names of its goal and of where it came from.</summary>
public sealed record SetAsideLine(SetAside SetAside, string Goal, string From)
{
    public override string ToString() => Goal;
}

/// <summary>A transaction with its account names filled in.</summary>
public sealed record TransactionLine(Transaction Transaction, string Accounts)
{
    public string Category => Transaction.Kind == TransactionKind.Transfer
        ? "Transfer" : string.Join(", ", Transaction.Parts.Select(p => p.Category));

    public override string ToString() => Transaction.Payee;
}

/// <summary>Everything the Finance page shows. Balances always follow from the transactions.</summary>
public sealed record FinanceSnapshot
{
    public const int ChartCategories = 5;
    public const string OtherCategory = "Other";

    public static FinanceSnapshot Empty { get; } = new();

    public IReadOnlyList<Account> Accounts { get; init; } = [];
    public IReadOnlyList<Transaction> Transactions { get; init; } = [];
    public IReadOnlyList<Budget> Budgets { get; init; } = [];
    public IReadOnlyList<Bill> Bills { get; init; } = [];
    public IReadOnlyList<SavingsGoal> Goals { get; init; } = [];
    public IReadOnlyList<Holding> Holdings { get; init; } = [];

    public IReadOnlyList<Paycheck> Paychecks { get; init; } = [];
    public IReadOnlyList<Payday> Paydays { get; init; } = [];
    public IReadOnlyList<SetAside> SetAsides { get; init; } = [];
    public IReadOnlyList<StatementCheck> Checks { get; init; } = [];
    public IReadOnlyList<HoldingTrade> Trades { get; init; } = [];
    public IReadOnlyList<HoldingPrice> Prices { get; init; } = [];

    /// <summary>What the investments were worth on each day something changed, oldest first.</summary>
    public IReadOnlyList<DatedAmount> InvestmentHistory { get; init; } = [];

    public IReadOnlyList<AccountLine> AccountLines => Accounts.Select(a => new AccountLine(a, BalanceOf(a))
    {
        Checked = LastCheck(a)?.Date,
        CanCheck = !HasHoldings(a),
    }).ToList();
    public IReadOnlyList<AccountLine> Debts => AccountLines.Where(a => a.Account.IsDebt).ToList();
    public decimal Assets => AccountLines.Where(a => a.Balance > 0).Sum(a => a.Balance);
    public decimal Liabilities => -AccountLines.Where(a => a.Balance < 0).Sum(a => a.Balance);
    public decimal NetWorth => Assets - Liabilities;
    public decimal InvestmentValue => AccountLines.Where(a => a.Account.Kind == AccountKind.Investment).Sum(a => a.Balance);

    /// <summary>Every category in use, for suggestions.</summary>
    public IReadOnlyList<string> Categories =>
        Budgets.Select(b => b.Category).Concat(Transactions.SelectMany(t => t.Parts).Select(p => p.Category)).Concat(Bills.Select(b => b.Category))
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    public static double PercentOf(decimal part, decimal whole) =>
        whole <= 0 ? 0 : (double)Math.Clamp(part / whole * 100, 0, 100);

    /// <summary>First and last day of the period. A period that is still running ends today.</summary>
    public static (DateOnly From, DateOnly To) RangeOf(FinancePeriod period, DateOnly today)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        return period switch
        {
            FinancePeriod.LastMonth => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            FinancePeriod.LastThreeMonths => (monthStart.AddMonths(-2), today),
            FinancePeriod.AllTime => (DateOnly.MinValue, today),
            _ => (monthStart, today),
        };
    }

    public string AccountName(Guid? id) => Accounts.FirstOrDefault(a => a.Id == id)?.Name ?? "";

    /// <summary>An investment account with holdings is worth its holdings. Any other balance follows its transactions.</summary>
    public decimal BalanceOf(Account account)
    {
        return HasHoldings(account)
            ? Holdings.Where(h => h.AccountId == account.Id).Sum(h => h.Value)
            : account.Opening + Transactions.Sum(t => EffectOn(account, t));
    }

    public bool HasHoldings(Account account) => account.Kind == AccountKind.Investment && Holdings.Any(h => h.AccountId == account.Id);

    /// <summary>How much a transaction added to an account, negative when it took money out.</summary>
    public static decimal EffectOn(Account account, Transaction t) =>
        (t.AccountId == account.Id ? t.Kind == TransactionKind.Income ? t.Amount : -t.Amount : 0)
        + (t.ToAccountId == account.Id ? t.Amount : 0);

    public StatementCheck? LastCheck(Account account) =>
        Checks.Where(c => c.AccountId == account.Id).OrderBy(c => c.Date).ThenBy(c => c.Id).LastOrDefault();

    /// <summary>The balance from only the transactions that were already found on a statement.</summary>
    public decimal CheckedBalance(Account account)
    {
        var seen = CheckedIds(account);
        return account.Opening + Transactions.Where(t => seen.Contains(t.Id)).Sum(t => EffectOn(account, t));
    }

    /// <summary>Transactions up to a day that were not on an earlier statement, oldest first.</summary>
    public IReadOnlyList<StatementEntry> NotChecked(Account account, DateOnly until)
    {
        var seen = CheckedIds(account);
        return Transactions
            .Where(t => (t.AccountId == account.Id || t.ToAccountId == account.Id) && t.Date <= until && !seen.Contains(t.Id))
            .OrderBy(t => t.Date).ThenBy(t => t.Id)
            .Select(t => new StatementEntry(t, EffectOn(account, t)))
            .ToList();
    }

    private HashSet<Guid> CheckedIds(Account account) =>
        Checks.Where(c => c.AccountId == account.Id).SelectMany(c => c.Transactions).ToHashSet();

    public decimal SavedFor(SavingsGoal goal) => goal.Saved + SetAsides.Where(s => s.GoalId == goal.Id).Sum(s => s.Amount);

    /// <summary>What an income puts toward each goal that asks for a share of it, without going past the target.</summary>
    public IReadOnlyList<SetAside> SharesOf(Transaction income) =>
        Goals.Where(g => g.Share > 0)
            .Select(g => new SetAside(Guid.CreateVersion7(), g.Id, income.Date,
                Math.Min(Math.Round(income.Amount * g.Share!.Value / 100, 2, MidpointRounding.AwayFromZero), g.Target - SavedFor(g)))
            {
                TransactionId = income.Id,
            })
            .Where(s => s.Amount > 0)
            .ToList();

    public IReadOnlyList<SetAsideLine> SetAsideLines()
    {
        var goals = Goals.ToDictionary(g => g.Id, g => g.Name);
        var payees = Transactions.ToDictionary(t => t.Id, t => t.Payee);
        return SetAsides.OrderByDescending(s => s.Date).ThenByDescending(s => s.Id)
            .Select(s => new SetAsideLine(s, goals[s.GoalId], s.TransactionId is { } id ? $"From {payees[id]}" : s.Amount < 0 ? "Taken out" : "Added by hand"))
            .ToList();
    }

    /// <summary>Paychecks that came in, newest first.</summary>
    public IReadOnlyList<PaydayLine> PaydayLines()
    {
        var transactions = Transactions.ToDictionary(t => t.Id);
        return Paydays.Select(p => new PaydayLine(transactions[p.TransactionId], p.Estimate))
            .OrderByDescending(p => p.Transaction.Date).ToList();
    }

    public IReadOnlyList<HoldingLine> HoldingLines => Holdings.Select(h => new HoldingLine(h, CostOf(h))).ToList();

    /// <summary>Units of a holding without a recorded purchase.</summary>
    public decimal UnitsWithoutPurchase(Holding holding) =>
        holding.Units - Trades.Where(t => t.HoldingId == holding.Id).Sum(t => t.IsSale ? -t.Units : t.Units);

    /// <summary>What the units still owned cost, on average. A sale takes its part of the cost with it.</summary>
    private decimal? CostOf(Holding holding)
    {
        if (UnitsWithoutPurchase(holding) != 0) return null;
        decimal units = 0, cost = 0;
        foreach (var t in Trades.Where(t => t.HoldingId == holding.Id).OrderBy(t => t.Date).ThenBy(t => t.IsSale).ThenBy(t => t.Id))
        {
            if (t.IsSale)
            {
                if (t.Units > units) return null; // Sold before it was bought, so a date must be wrong.
                cost -= units == 0 ? 0 : cost * t.Units / units;
                units -= t.Units;
            }
            else
            {
                cost += t.Total;
                units += t.Units;
            }
        }

        return Math.Round(cost, 2, MidpointRounding.AwayFromZero);
    }

    private IEnumerable<CategoryPart> ExpenseParts(DateOnly from, DateOnly to) =>
        Transactions.Where(t => t.Kind == TransactionKind.Expense && t.Date >= from && t.Date <= to).SelectMany(t => t.Parts);

    /// <summary>What was spent on each category, biggest first. The name is empty for spending without one.</summary>
    public IReadOnlyList<CategoryPart> CategoryTotals(DateOnly from, DateOnly to) =>
        ExpenseParts(from, to)
            .GroupBy(p => p.Category, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new CategoryPart(g.Key, g.Sum(p => p.Amount)))
            .OrderByDescending(p => p.Amount)
            .ToList();

    /// <summary>An account that other records point to cannot be deleted.</summary>
    public bool IsInUse(Account account) =>
        Transactions.Any(t => t.AccountId == account.Id || t.ToAccountId == account.Id)
        || Bills.Any(b => b.AccountId == account.Id || b.ToAccountId == account.Id)
        || Holdings.Any(h => h.AccountId == account.Id)
        || Paychecks.Any(p => p.AccountId == account.Id);

    /// <summary>One value per day for the last days, carrying each known value forward. Starts at the first known day.</summary>
    public IReadOnlyList<DatedAmount> InvestmentTrend(DateOnly today, int days) =>
        Enumerable.Range(0, days)
            .Select(i => today.AddDays(i - days + 1))
            .Where(day => InvestmentHistory.Count > 0 && InvestmentHistory[0].Date <= day)
            .Select(day => new DatedAmount(day, InvestmentHistory.Last(v => v.Date <= day).Amount))
            .ToList();

    public decimal Total(TransactionKind kind, DateOnly from, DateOnly to) =>
        Transactions.Where(t => t.Kind == kind && t.Date >= from && t.Date <= to).Sum(t => t.Amount);

    /// <summary>Budget categories come first, then the biggest others. The first few keep their own slot; the rest become Other.</summary>
    public IReadOnlyList<CategorySpending> SpendingByCategory(DateOnly from, DateOnly to)
    {
        var named = Budgets.Select(b => b.Category)
            .Concat(CategoryTotals(DateOnly.MinValue, DateOnly.MaxValue).Select(p => p.Category).Where(c => c.Length > 0))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Take(ChartCategories)
            .ToList();
        var total = Total(TransactionKind.Expense, from, to);
        return ExpenseParts(from, to)
            .GroupBy(t => named.FindIndex(c => Same(c, t.Category)) is >= 0 and var i ? i : ChartCategories)
            .OrderBy(g => g.Key)
            .Select(g => new CategorySpending(
                g.Key < ChartCategories ? named[g.Key] : OtherCategory,
                g.Sum(t => t.Amount), (double)(g.Sum(t => t.Amount) / total), g.Key))
            .ToList();
    }

    /// <summary>Income and expenses for each of the last months, oldest first, including empty months.</summary>
    public IReadOnlyList<MonthlyFlow> CashFlow(DateOnly today, int months)
    {
        var current = new DateOnly(today.Year, today.Month, 1);
        return Enumerable.Range(1 - months, months)
            .Select(offset =>
            {
                var start = current.AddMonths(offset);
                var end = start.AddMonths(1).AddDays(-1);
                return new MonthlyFlow(start, Total(TransactionKind.Income, start, end), Total(TransactionKind.Expense, start, end));
            })
            .ToList();
    }

    /// <summary>One entry per day, including days with nothing spent.</summary>
    public IReadOnlyList<DatedAmount> DailySpending(DateOnly from, DateOnly to)
    {
        var byDay = Transactions.Where(t => t.Kind == TransactionKind.Expense).ToLookup(t => t.Date, t => t.Amount);
        return Enumerable.Range(0, Math.Max(0, to.DayNumber - from.DayNumber + 1))
            .Select(i => from.AddDays(i))
            .Select(day => new DatedAmount(day, byDay[day].Sum()))
            .ToList();
    }

    public IReadOnlyList<TransactionLine> FindTransactions(TransactionKind? kind, string? text, DateOnly from, DateOnly to)
    {
        var query = text?.Trim() ?? "";
        bool Matches(string value) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        return Transactions
            .Where(t => (kind is null || t.Kind == kind) && t.Date >= from && t.Date <= to)
            .Select(t => new TransactionLine(t, t.ToAccountId is null
                ? AccountName(t.AccountId)
                : $"{AccountName(t.AccountId)} to {AccountName(t.ToAccountId)}"))
            .Where(t => Matches(t.Transaction.Payee) || Matches(t.Category) || Matches(t.Accounts))
            .OrderByDescending(t => t.Transaction.Date).ThenByDescending(t => t.Transaction.Id)
            .ToList();
    }

    public IReadOnlyList<Bill> BillsDueWithin(DateOnly today, int days) =>
        Bills.Where(b => b.Due <= today.AddDays(days)).OrderBy(b => b.Due).ToList();

    public IReadOnlyList<ProgressLine> BudgetLines(DateOnly today)
    {
        var (from, to) = RangeOf(FinancePeriod.ThisMonth, today);
        return Budgets.Select(b =>
        {
            var spent = ExpenseParts(from, to).Where(p => Same(p.Category, b.Category)).Sum(p => p.Amount);
            var left = b.Limit - spent;
            return new ProgressLine(b, b.Category, $"{spent:C0} of {b.Limit:C0}", PercentOf(spent, b.Limit),
                left < 0 ? $"Over by {-left:C0}" : $"{left:C0} left", left < 0);
        }).ToList();
    }

    public IReadOnlyList<ProgressLine> GoalLines() =>
        Goals.Select(g =>
        {
            var saved = SavedFor(g);
            var percent = PercentOf(saved, g.Target);
            var share = g.Share > 0 ? $" \u00B7 {g.Share:0.##}% of each income" : "";
            return new ProgressLine(g, g.Name, $"{saved:C0} of {g.Target:C0}{share}", percent, $"{percent:0}%");
        }).ToList();

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
}
