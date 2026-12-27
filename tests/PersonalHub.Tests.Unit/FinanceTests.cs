using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Finance;

namespace PersonalHub.Tests.Unit;

public class FinanceTests
{
    private static readonly DateOnly Today = new(2026, 3, 15);
    private static readonly Account Main = new(Guid.CreateVersion7(), "a", AccountKind.Checking);
    private static readonly Account Card = new(Guid.CreateVersion7(), "b", AccountKind.CreditCard) { Opening = -300m };

    private static readonly FinanceSnapshot Small = new()
    {
        Accounts = [Main, Card],
        Budgets = [new(Guid.CreateVersion7(), "Food", 100m), new(Guid.CreateVersion7(), "Fun", 50m)],
        Transactions =
        [
            Move(new(2026, 3, 1), "job", "Salary", Main, TransactionKind.Income, 900m),
            Move(new(2026, 3, 2), "shop", "food", Card, TransactionKind.Expense, 130m),
            Move(new(2026, 3, 3), "other", "", Card, TransactionKind.Expense, 70m),
            Move(new(2026, 3, 4), "move", "", Main, TransactionKind.Transfer, 400m) with { ToAccountId = Card.Id },
            Move(new(2026, 2, 28), "shop", "Fun", Card, TransactionKind.Expense, 20m),
        ],
    };

    private static Transaction Move(DateOnly date, string payee, string category, Account account, TransactionKind kind, decimal amount) =>
        new(Guid.CreateVersion7(), date, payee, kind, amount, account.Id) { Category = category };

    [Fact]
    public void Without_budgets_the_biggest_categories_are_named()
    {
        var named = (Small with { Budgets = [] }).SpendingByCategory(new(2026, 2, 1), Today);
        Assert.Equal(["food", "Fun", "Other"], named.Select(c => c.Category));
    }

    [Fact]
    public void Investment_trend_carries_values_forward_from_the_first_known_day()
    {
        var data = new FinanceSnapshot { InvestmentHistory = [new(new(2026, 3, 12), 5m), new(new(2026, 3, 14), 8m)] };
        Assert.Equal([5m, 5m, 8m, 8m], data.InvestmentTrend(Today, 30).Select(d => d.Amount));
        Assert.Empty(Small.InvestmentTrend(Today, 30));
    }

    [Fact]
    public void Balances_follow_from_the_transactions() =>
        Assert.Equal((500m, 120m, 380m), (Small.Assets, Small.Liabilities, Small.NetWorth));

    [Fact]
    public void Transfers_are_neither_income_nor_expense()
    {
        var march = Small.CashFlow(Today, 2)[^1];
        Assert.Equal((900m, 200m, 700m), (march.Income, march.Expenses, march.Net));
    }

    [Fact]
    public void Cash_flow_keeps_empty_months_in_order()
    {
        var flow = Small.CashFlow(Today, 6);
        Assert.Equal(new DateOnly(2025, 10, 1), flow[0].Month);
        Assert.Equal((6, 0m), (flow.Count, flow[0].Net));
    }

    [Fact]
    public void Categories_keep_their_slot_and_the_rest_become_other()
    {
        var march = Small.SpendingByCategory(new(2026, 3, 1), Today);
        Assert.Equal([("Food", 0), ("Other", FinanceSnapshot.ChartCategories)], march.Select(c => (c.Category, c.Slot)));
        Assert.Equal(1.0, march.Sum(c => c.Share), 6);
        Assert.Equal(1, Assert.Single(Small.SpendingByCategory(new(2026, 2, 1), new(2026, 2, 28))).Slot);
        Assert.Empty(Small.SpendingByCategory(new(2025, 1, 1), new(2025, 1, 31)));
    }

    [Fact]
    public void Budget_lines_flag_overspending()
    {
        var lines = Small.BudgetLines(Today);
        Assert.Equal((true, 100.0), (lines[0].IsOver, lines[0].Percent));
        Assert.StartsWith("Over by", lines[0].Note);
        Assert.Equal((false, 0.0), (lines[1].IsOver, lines[1].Percent));
    }

    [Theory]
    [InlineData(FinancePeriod.ThisMonth, "2026-01-01", "2026-01-10")]
    [InlineData(FinancePeriod.LastMonth, "2025-12-01", "2025-12-31")]
    [InlineData(FinancePeriod.LastThreeMonths, "2025-11-01", "2026-01-10")]
    public void Periods_cross_the_year_correctly(FinancePeriod period, string from, string to) =>
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(to)), FinanceSnapshot.RangeOf(period, new(2026, 1, 10)));

    [Fact]
    public void Transactions_can_be_searched_and_come_newest_first()
    {
        Assert.Equal(2, Small.FindTransactions(TransactionKind.Expense, "SHOP", new(2026, 2, 1), Today).Count);
        Assert.Single(Small.FindTransactions(TransactionKind.Expense, "SHOP", new(2026, 3, 1), Today));
        Assert.Equal("a to b", Small.FindTransactions(TransactionKind.Transfer, "", new(2026, 3, 1), Today)[0].Accounts);
        Assert.Equal("move", Small.FindTransactions(null, "", new(2026, 3, 1), Today)[0].Transaction.Payee);
    }

    [Theory]
    [InlineData(14_800, 15_500)]
    [InlineData(100, 100)]
    [InlineData(0, 3)]
    public void Range_contains_every_value(double min, double max)
    {
        var (low, high) = ChartScale.NiceRange(min, max);
        Assert.True(low <= min && high >= max && high > low);
    }

    [Fact]
    public void A_split_purchase_counts_toward_each_of_its_categories()
    {
        var split = Move(Today, "store", "", Card, TransactionKind.Expense, 30m) with { Splits = [new("Food", 20m), new("Fun", 10m)] };
        var data = Small with { Transactions = [.. Small.Transactions, split] };
        Assert.Equal([("food", 150m), ("", 70m), ("Fun", 10m)], data.CategoryTotals(new(2026, 3, 1), Today).Select(p => (p.Category, p.Amount)));
        Assert.Equal(230m, data.Total(TransactionKind.Expense, new(2026, 3, 1), Today));
        Assert.Contains("Fun", data.Categories);
        Assert.Single(data.FindTransactions(null, "fun", new(2026, 3, 1), Today), l => l.Transaction == split);
    }

    [Fact]
    public void Paychecks_are_estimated_and_never_counted_as_income()
    {
        var pay = new Paycheck(Guid.CreateVersion7(), "Job", 2_000m, Today, Main.Id) { Repeat = PayRepeat.EveryTwoWeeks, TaxRate = 20, SavingsRate = 5, OtherDeductions = 100 };
        Assert.Equal((1_400m, 1_400m * 26 / 12), (pay.Estimate, pay.MonthlyEstimate));
        Assert.Equal(0m, (pay with { TaxRate = 100 }).Estimate);
        var data = Small with { Paychecks = [pay] };
        Assert.Equal((Small.NetWorth, 900m), (data.NetWorth, data.CashFlow(Today, 1)[0].Income));
    }

    [Theory]
    [InlineData(PayRepeat.EveryWeek, "2026-01-30", "2026-02-06", "2026-02-13")]
    [InlineData(PayRepeat.EveryTwoWeeks, "2026-01-30", "2026-02-13", "2026-02-27")]
    [InlineData(PayRepeat.FirstAndFifteenth, "2026-01-15", "2026-02-01", "2026-02-15")]
    [InlineData(PayRepeat.FifteenthAndLast, "2026-01-31", "2026-02-15", "2026-02-28")]
    [InlineData(PayRepeat.EveryMonth, "2026-01-31", "2026-02-28", "2026-03-31")]
    public void Paydays_follow_their_schedule(PayRepeat repeat, string first, string second, string third)
    {
        var next = new Paycheck(Guid.CreateVersion7(), "Job", 1m, DateOnly.Parse(first), Main.Id) { Repeat = repeat }.Next();
        Assert.Equal((DateOnly.Parse(second), DateOnly.Parse(third)), (next.NextDate, next.Next().NextDate));
    }

    [Fact]
    public void Shares_stop_at_the_target()
    {
        var goals = (SavingsGoal[])[new(Guid.CreateVersion7(), "a", 0m, 1_000m) { Share = 10 }, new(Guid.CreateVersion7(), "b", 95m, 100m) { Share = 10 }, new(Guid.CreateVersion7(), "c", 100m, 100m) { Share = 10 }, new(Guid.CreateVersion7(), "d", 0m, 100m)];
        var shares = (Small with { Goals = goals }).SharesOf(Small.Transactions[0]);
        Assert.Equal([90m, 5m], shares.Select(s => s.Amount));
    }

    [Fact]
    public void A_statement_check_leaves_out_what_an_earlier_one_had()
    {
        var early = Small.Transactions.Where(t => t.Date.Month == 2).ToList();
        var data = Small with { Checks = [new(Guid.CreateVersion7(), Card.Id, new(2026, 2, 28), -320m) { Transactions = early.Select(t => t.Id).ToList() }] };
        Assert.Equal(-320m, data.CheckedBalance(Card));
        Assert.Equal([-130m, -70m], data.NotChecked(Card, new(2026, 3, 3)).Select(e => e.Amount));
        Assert.Equal(400m, data.NotChecked(Card, Today)[^1].Amount);
        Assert.Equal(new DateOnly(2026, 2, 28), data.AccountLines[1].Checked);
    }

    [Fact]
    public void Cost_follows_purchases_and_sales()
    {
        var holding = new Holding(Guid.CreateVersion7(), Main.Id, "H", 15m, 12m);
        HoldingTrade Trade(int day, decimal units, decimal price, bool sale = false) =>
            new(Guid.CreateVersion7(), holding.Id, new(2026, 3, day), units, price) { IsSale = sale };
        HoldingLine Line(params HoldingTrade[] trades) => (Small with { Holdings = [holding], Trades = trades }).HoldingLines[0];

        Assert.Null(Line().Cost);
        Assert.Null(Line(Trade(1, 10m, 10m)).Gain);
        var line = Line(Trade(3, 5m, 30m, sale: true), Trade(1, 10m, 10m), Trade(2, 10m, 20m));
        Assert.Equal((225m, -45m), (line.Cost, line.Gain));
        Assert.Null(Line(Trade(1, 5m, 30m, sale: true), Trade(2, 20m, 10m)).Cost);
    }
}
