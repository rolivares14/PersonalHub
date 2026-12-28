using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Navigation;

namespace PersonalHub.App.Views;

public sealed partial class FinancePage : Page, IRecordPage, IPlacePage
{
    private MainWindow _shell = null!;
    private FinanceSnapshot _data = FinanceSnapshot.Empty;
    private DateOnly _today;
    private Guid? _holdingId;

    public FinancePage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        NothingYet.Show(NavigationCatalog.Find(NavigationCatalog.FinanceKey)!);
        ShowTab();
        _ = new CardFlow(
            Overview,
            wide: [3, 3, 3, 3, 6, 6, 4, 4, 4],
            medium: [6, 6, 6, 6, 12, 12, 6, 6, 12],
            narrow: [12, 12, 12, 12, 12, 12, 12, 12, 12]);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Refresh();
    }

    private sealed record Spot(int Tab, int Period, Guid? Holding);

    public object Place => new Spot(Tabs.Items.IndexOf(Tabs.SelectedItem), PeriodChoice.SelectedIndex, ShownHolding?.Id);

    public void GoTo(object place)
    {
        var spot = (Spot)place;
        if (spot.Tab >= 0) Tabs.SelectedItem = Tabs.Items[spot.Tab];
        PeriodChoice.SelectedIndex = spot.Period;
        _holdingId = spot.Holding;
        ShowHolding();
    }

    private void OnSampleChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        _today = DateOnly.FromDateTime(DateTime.Now);
        _data = _shell.Data.Finance();
        var isEmpty = _data.Accounts.Count == 0 && _data.Budgets.Count == 0 && _data.Goals.Count == 0;

        NothingYet.Visibility = Display.VisibleIf(isEmpty);
        Filled.Visibility = Display.VisibleIf(!isEmpty);
        AddSetAside.IsEnabled = _data.Goals.Count > 0;
        AddTransaction.IsEnabled = AddPaycheck.IsEnabled = AddBill.IsEnabled = _data.Accounts.Count > 0;
        AddHolding.IsEnabled = _data.Accounts.Any(a => a.Kind == AccountKind.Investment);
        ShowPeriodChoice();

        NetWorthTile.Value = Display.WholeMoney(_data.NetWorth);
        AssetsTile.Value = Display.WholeMoney(_data.Assets);
        LiabilitiesTile.Value = Display.WholeMoney(_data.Liabilities);

        var flow = _data.CashFlow(_today, 6);
        var hasTransactions = _data.Transactions.Count > 0;
        FlowChart.Show(flow);
        FlowCard.IsEmpty = !hasTransactions;
        ReportsCard.IsEmpty = !Fill(ReportList, hasTransactions ? flow.Reverse().ToList() : []);

        InvestedTotal.Text = Display.Money(_data.InvestmentValue);
        var trend = _data.InvestmentTrend(_today, 30);
        InvestedChart.Show(trend, "Investment value", fromZero: false);
        InvestedChart.Visibility = Display.VisibleIf(trend.Count > 1);
        InvestedCard.IsEmpty = trend.Count == 0;
        HoldingsCard.Detail = $"Total {_data.InvestmentValue:C2}";

        GoalsCard.IsEmpty = !Fill(GoalPreview, _data.GoalLines());
        SavingsCard.IsEmpty = !Fill(SavingsList, _data.GoalLines());
        SetAsideCard.IsEmpty = !Fill(SetAsideList, _data.SetAsideLines());
        PayCard.IsEmpty = !Fill(PayList, _data.Paychecks.OrderBy(p => p.NextDate).ToList());
        PayCard.Detail = PayCard.IsEmpty ? "" : $"About {_data.Paychecks.Sum(p => p.MonthlyEstimate):C0} a month";
        PaidCard.IsEmpty = !Fill(PaidList, _data.PaydayLines());
        SoonCard.IsEmpty = !Fill(SoonList, _data.BillsDueWithin(_today, 7));
        BillsCard.IsEmpty = !Fill(BillList, _data.Bills.OrderBy(b => b.Due).ToList());
        BudgetsCard.IsEmpty = !Fill(BudgetList, _data.BudgetLines(_today));
        DebtCard.IsEmpty = !Fill(DebtList, _data.Debts);
        HoldingsCard.IsEmpty = !Fill(HoldingList, _data.HoldingLines);
        AccountsCard.IsEmpty = !Fill(AccountList, _data.AccountLines);
        TransactionsCard.IsEmpty = !hasTransactions;
        ShowHolding();
        ShowPeriod();
    }

    private static bool Fill<T>(ItemsControl list, IReadOnlyList<T> items)
    {
        list.ItemsSource = items;
        return items.Count > 0;
    }

    private void ShowPeriod()
    {
        var (from, to) = SelectedRange;
        var spent = _data.Total(TransactionKind.Expense, from, to);

        FlowTile.Value = (_data.Total(TransactionKind.Income, from, to) - spent).ToString("C0");
        SpendingCard.Detail = from == DateOnly.MinValue ? "All time" : $"{from:MMM d} to {to:MMM d}";
        SpendingCard.IsEmpty = spent == 0;
        SpendingTotal.Text = Display.Money(spent);
        CategoryChart.Show(_data.SpendingByCategory(from, to));
        TransactionsCard.Detail = SpendingCard.Detail;
        ShowTransactions();
    }

    private (DateOnly From, DateOnly To) SelectedRange =>
        FinanceSnapshot.RangeOf((FinancePeriod)Math.Max(0, PeriodChoice.SelectedIndex), _today);

    /// <summary>Only the Overview and Transactions tabs depend on the period; the others have a fixed one.</summary>
    private void ShowPeriodChoice() =>
        PeriodChoice.Visibility = Display.VisibleIf(Filled.Visibility == Visibility.Visible && Tabs.SelectedItem?.Text is "Overview" or "Transactions");

    private void ShowTransactions()
    {
        TransactionKind? kind = KindFilter.SelectedIndex > 0 ? (TransactionKind)(KindFilter.SelectedIndex - 1) : null;
        var (from, to) = SelectedRange;
        var hasMatches = Fill(TransactionList, _data.FindTransactions(kind, TransactionSearch.Text, from, to));
        NoMatches.Visibility = Display.VisibleIf(!hasMatches);
    }

    // These also fire while the page is still being built, before the controls below them exist.
    private void OnPeriodChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryChart is null) return;
        ShowPeriod();
        _shell?.NotePlace();
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TransactionList is not null) ShowTransactions();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ShowTransactions();

    private void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (Panels is null) return;
        ShowTab();
        Tabs.SelectedItem?.StartBringIntoView(); // In a narrow window the last tabs are off to the side.
        _shell?.NotePlace();
    }

    private void ShowTab()
    {
        var selected = Tabs.Items.IndexOf(Tabs.SelectedItem);
        for (var i = 0; i < Panels.Children.Count; i++)
        {
            Panels.Children[i].Visibility = Display.VisibleIf(i == selected);
        }

        ShowPeriodChoice();
    }

    private void OnTileOpened(object? sender, EventArgs e) =>
        Tabs.SelectedItem = Tabs.Items.First(t => t.Text == ((StatTile)sender!).Target);

    public async void Open(IRecord record)
    {
        var tab = record switch
        {
            Transaction => "Transactions",
            Bill => "Bills",
            Paycheck => "Pay",
            Budget => "Budgets",
            SavingsGoal => "Savings",
            Core.Finance.Holding => "Investments",
            _ => "Accounts",
        };
        if (record is Transaction t && t.Date < SelectedRange.From) PeriodChoice.SelectedIndex = (int)FinancePeriod.AllTime;
        Tabs.SelectedItem = Tabs.Items.First(i => i.Text == tab);
        if (record is Holding holding) ShowHolding(holding.Id);
        else await EditRecord(record);
    }

    private async void OnRecordClicked(object sender, ItemClickEventArgs e) => await EditRecord(e.ClickedItem switch
    {
        AccountLine a => a.Account,
        TransactionLine t => t.Transaction,
        ProgressLine p => p.Record,
        PaydayLine p => p.Transaction,
        SetAsideLine s => s.SetAside,
        _ => (IRecord)e.ClickedItem,
    });

    private Task EditRecord(IRecord record) => record switch
    {
        Account a => Edit(a),
        Transaction t => Edit(t),
        Bill b => Edit(b),
        Budget b => Edit(b),
        SavingsGoal g => Edit(g),
        Paycheck p => Edit(p),
        SetAside s => Edit(s),
        Holding h => Edit(h),
        _ => Task.CompletedTask,
    };

    private async void OnAddTransaction(object sender, RoutedEventArgs e) =>
        await Edit(new Transaction(Guid.CreateVersion7(), _today, "", TransactionKind.Expense, 0, _data.Accounts[0].Id), isNew: true);

    private async void OnAddAccount(object sender, RoutedEventArgs e) =>
        await Edit(new Account(Guid.CreateVersion7(), "", AccountKind.Checking), isNew: true);

    private async void OnAddBudget(object sender, RoutedEventArgs e) =>
        await Edit(new Budget(Guid.CreateVersion7(), "", 0), isNew: true);

    private async void OnAddBill(object sender, RoutedEventArgs e) =>
        await Edit(new Bill(Guid.CreateVersion7(), "", 0, _today, _data.Accounts[0].Id) { Repeat = Repeat.Monthly }, isNew: true);

    private async void OnAddGoal(object sender, RoutedEventArgs e) =>
        await Edit(new SavingsGoal(Guid.CreateVersion7(), "", 0, 0), isNew: true);

    private async void OnAddHolding(object sender, RoutedEventArgs e) =>
        await Edit(new Holding(Guid.CreateVersion7(), _data.Accounts.First(a => a.Kind == AccountKind.Investment).Id, "", 0, 0), isNew: true);

    private async void OnAddPaycheck(object sender, RoutedEventArgs e) =>
        await Edit(new Paycheck(Guid.CreateVersion7(), "", 0, _today, _data.Accounts[0].Id) { Repeat = PayRepeat.EveryTwoWeeks }, isNew: true);

    private async void OnAddSetAside(object sender, RoutedEventArgs e) =>
        await Edit(new SetAside(Guid.CreateVersion7(), _data.Goals[0].Id, _today, 0), isNew: true);

    private async Task Edit(Account account, bool isNew = false)
    {
        var hasHoldings = _data.Holdings.Any(h => h.AccountId == account.Id);
        var moved = (_data with { Holdings = [] }).BalanceOf(account) - account.Opening;
        var balanceNow = account.Opening + moved;
        var form = new FormDialog(_shell, isNew ? "New account" : "Edit account", canDelete: !isNew && !_data.IsInUse(account));
        var showFor = (AccountKind _) => { };
        var name = form.AddText("Name", account.Name, required: true);
        var kind = form.AddChoice("Type", Enum.GetValues<AccountKind>().Select(Account.KindName), (int)account.Kind, i => showFor((AccountKind)i));
        var balance = form.AddNumber("Balance today", account.IsDebt ? -balanceNow : balanceNow, allowZero: true, allowNegative: true);
        var showBalance = form.LastField();
        var owed = form.AddNumber("You owe today", account.IsDebt ? -balanceNow : balanceNow, allowZero: true, allowNegative: true);
        var showOwed = form.LastField();
        var rate = form.AddNumber("Yearly interest rate, in percent", account.Rate, required: false, allowZero: true);
        var showRate = form.LastField();
        var borrowed = form.AddNumber("Amount first borrowed", account.Borrowed, required: false);
        var showBorrowed = form.LastField();
        showFor = k =>
        {
            var isDebt = k is AccountKind.CreditCard or AccountKind.Loan;
            showBalance(!isDebt && !hasHoldings);
            showOwed(isDebt && !hasHoldings);
            showRate(isDebt);
            showBorrowed(k == AccountKind.Loan);
        };
        showFor(account.Kind);
        form.AddCheck(() => hasHoldings && (AccountKind)kind() != AccountKind.Investment
            ? "This account has holdings, so it has to stay an investment account." : null);
        await Save(form, account, () =>
        {
            var next = account with { Name = name(), Kind = (AccountKind)kind() };
            return next with
            {
                Opening = hasHoldings ? account.Opening : (next.IsDebt ? -owed()!.Value : balance()!.Value) - moved,
                Rate = next.IsDebt ? rate() : null,
                Borrowed = next.Kind == AccountKind.Loan ? borrowed() : null,
            };
        }, account.Name);
    }

    private async Task Edit(Transaction transaction, bool isNew = false)
    {
        var accounts = _data.Accounts;
        var payees = _data.Transactions.Select(t => t.Payee).Distinct(StringComparer.CurrentCultureIgnoreCase).Order().ToList();
        var form = new FormDialog(_shell, isNew ? "New transaction" : "Edit transaction", canDelete: !isNew);
        var showFor = (TransactionKind _) => { };
        var kind = form.AddChoice("Type", Enum.GetNames<TransactionKind>(), (int)transaction.Kind, i => showFor((TransactionKind)i));
        var amount = form.AddNumber("Amount", isNew ? null : transaction.Amount);
        var payee = form.AddSuggestions("Description", transaction.Payee, payees, required: true);
        var date = form.AddDate("Date", transaction.Date, required: true);
        var account = form.AddChoice("Account", accounts.Select(a => a.Name), IndexOf(accounts, transaction.AccountId));
        var to = form.AddChoice("To account", accounts.Select(a => a.Name), IndexOf(accounts, transaction.ToAccountId));
        var showTo = form.LastField();
        var category = form.AddSuggestions("Category", transaction.Category, _data.Categories);
        var showCategory = form.LastField();
        var parts = form.AddCategories(transaction.Parts, _data.Categories, amount);
        var showParts = form.LastField();
        var share = AddShares(form, isNew);
        var showShare = form.LastField();
        showFor = k =>
        {
            showTo(k == TransactionKind.Transfer);
            showCategory(k == TransactionKind.Income);
            showParts(k == TransactionKind.Expense);
            if (share is not null) showShare(k == TransactionKind.Income);
        };
        showFor(transaction.Kind);
        form.AddCheck(() => date() > _today ? "The date is in the future. Add it as a bill instead." : null);
        form.AddCheck(() => (TransactionKind)kind() == TransactionKind.Transfer && to() == account()
            ? "A transfer needs two different accounts." : null);
        var hasShares = _data.SetAsides.Any(s => s.TransactionId == transaction.Id);
        await SaveWith(form, transaction, () =>
        {
            var chosen = (TransactionKind)kind();
            var split = chosen == TransactionKind.Expense ? parts() : [];
            var next = new Transaction(transaction.Id, date()!.Value, payee(), chosen, amount()!.Value, accounts[account()].Id)
            {
                Category = chosen == TransactionKind.Income ? category() : split.Count == 1 ? split[0].Category : "",
                Splits = split.Count > 1 ? split : [],
                ToAccountId = chosen == TransactionKind.Transfer ? accounts[to()].Id : null,
            };
            _shell.Data.Save([next, .. share?.Invoke() == true ? _data.SharesOf(next) : []]);
        }, transaction.Payee, hasShares ? "What was set aside from it for savings goals is removed too." : "This cannot be undone.");
    }

    /// <summary>Offers to put part of a new income toward the goals that ask for it. Returns null when none do.</summary>
    private Func<bool>? AddShares(FormDialog form, bool isNew)
    {
        var goals = _data.Goals.Where(g => g.Share > 0 && _data.SavedFor(g) < g.Target).Select(g => $"{g.Name} {g.Share:0.##}%").ToList();
        return isNew && goals.Count > 0 ? form.AddCheckBox($"Set aside for {string.Join(", ", goals)}", isChecked: true) : null;
    }

    private async Task Edit(Paycheck paycheck, bool isNew = false)
    {
        var accounts = _data.Accounts;
        var form = new FormDialog(_shell, isNew ? "New paycheck" : "Edit paycheck", canDelete: !isNew);
        var name = form.AddText("Name", paycheck.Name, required: true);
        var gross = form.AddNumber("Pay before deductions", isNew ? null : paycheck.Gross);
        var tax = form.AddNumber("Taxes, in percent", isNew ? null : paycheck.TaxRate, required: false, allowZero: true);
        var savings = form.AddNumber("Retirement and similar, in percent", isNew ? null : paycheck.SavingsRate, required: false, allowZero: true);
        var other = form.AddNumber("Insurance and other amounts", isNew ? null : paycheck.OtherDeductions, required: false, allowZero: true);
        form.AddNote("Your last pay stub has these numbers. This is only an estimate.");
        var next = form.AddDate("Next payday", paycheck.NextDate, required: true);
        var repeat = form.AddChoice("Repeats", Enum.GetValues<PayRepeat>().Select(Paycheck.RepeatName), (int)paycheck.Repeat);
        var account = form.AddChoice("Paid into", accounts.Select(a => a.Name), IndexOf(accounts, paycheck.AccountId));
        Paycheck Read() => paycheck with
        {
            Name = name(),
            Gross = gross()!.Value,
            TaxRate = tax() ?? 0,
            SavingsRate = savings() ?? 0,
            OtherDeductions = other() ?? 0,
            NextDate = next()!.Value,
            Day = next() == paycheck.NextDate ? paycheck.Day : next()!.Value.Day,
            Repeat = (PayRepeat)repeat(),
            AccountId = accounts[account()].Id,
        };
        form.AddCheck(() => Read().Estimate == 0 ? "The deductions leave nothing to be paid." : null);
        await Save(form, paycheck, Read, paycheck.Name, "Pay you already recorded is kept as income, without its estimate.");
    }

    private async void OnRecordPay(object sender, RoutedEventArgs e)
    {
        var paycheck = (Paycheck)((FrameworkElement)sender).Tag;
        var form = new FormDialog(_shell, $"Record {paycheck.Name}");
        form.AddNote($"The estimate was {paycheck.Estimate:C2}.");
        var amount = form.AddNumber("Amount you received", null);
        var date = form.AddDate("Date", paycheck.NextDate < _today ? paycheck.NextDate : _today, required: true);
        var share = AddShares(form, isNew: true);
        form.AddCheck(() => date() > _today ? "The date is in the future." : null);
        if (await form.ShowAsync() != ContentDialogResult.Primary) return;
        var income = new Transaction(Guid.CreateVersion7(), date()!.Value, paycheck.Name, TransactionKind.Income, amount()!.Value, paycheck.AccountId) { Category = "Salary" };
        var payday = new Payday(Guid.CreateVersion7(), paycheck.Id, income.Id, paycheck.Estimate);
        if (_shell.Try(() => _shell.Data.Save([income, payday, paycheck.Next(), .. share?.Invoke() == true ? _data.SharesOf(income) : []]))) Refresh();
    }

    private async Task Edit(SetAside setAside, bool isNew = false)
    {
        var goals = _data.Goals;
        var form = new FormDialog(_shell, isNew ? "Set money aside" : "Edit set-aside", canDelete: !isNew);
        var goal = form.AddChoice("Goal", goals.Select(g => g.Name), goals.ToList().FindIndex(g => g.Id == setAside.GoalId));
        var amount = form.AddNumber("Amount", isNew ? null : setAside.Amount, allowNegative: true);
        form.AddNote("Use a minus, such as -50, to take money back out. Your account balances stay the same.");
        var date = form.AddDate("Date", setAside.Date, required: true);
        form.AddCheck(() => date() > _today ? "The date is in the future." : null);
        form.AddCheck(() =>
        {
            var before = goals[goal()].Id == setAside.GoalId && !isNew ? setAside.Amount : 0;
            return _data.SavedFor(goals[goal()]) - before + amount() < 0 ? "That is more than the goal has." : null;
        });
        await Save(form, setAside, () => setAside with { GoalId = goals[goal()].Id, Amount = amount()!.Value, Date = date()!.Value }, "this set-aside");
    }

    private async void OnCheckStatement(object sender, RoutedEventArgs e)
    {
        var account = ((AccountLine)((FrameworkElement)sender).Tag).Account;
        var dialog = new StatementDialog(_shell, _data, account, _today);
        var saved = await dialog.ShowAsync() switch
        {
            ContentDialogResult.Primary => _shell.Try(() =>
            {
                var check = dialog.Check;
                if (dialog.Correction is { } correction) _shell.Data.Save(correction, check with { Transactions = [.. check.Transactions, correction.Id] });
                else _shell.Data.Save(check);
            }),
            ContentDialogResult.Secondary => await _shell.ConfirmAsync("Undo the last check?", "The transactions on it will be listed again. No transactions are deleted.", "Undo")
                && _shell.Try(() => _shell.Data.Delete(_data.LastCheck(account)!)),
            _ => false,
        };
        if (saved) Refresh();
    }

    private async Task Edit(Budget budget, bool isNew = false)
    {
        var form = new FormDialog(_shell, isNew ? "New budget" : "Edit budget", canDelete: !isNew);
        var category = form.AddSuggestions("Category", budget.Category, _data.Categories, required: true);
        var limit = form.AddNumber("Monthly limit", isNew ? null : budget.Limit);
        form.AddCheck(() => _data.Budgets.Any(b => b.Id != budget.Id && b.Category.Equals(category(), StringComparison.CurrentCultureIgnoreCase))
            ? "There is already a budget for that category." : null);
        await Save(form, budget, () => new Budget(budget.Id, category(), limit()!.Value), budget.Category, "Transactions are kept.");
    }

    private async Task Edit(Bill bill, bool isNew = false)
    {
        var accounts = _data.Accounts;
        var debts = accounts.Where(a => a.IsDebt).ToList();
        var form = new FormDialog(_shell, isNew ? "New bill" : "Edit bill", canDelete: !isNew);
        var showCategory = (bool _) => { };
        var name = form.AddText("Name", bill.Name, required: true);
        var amount = form.AddNumber("Amount", isNew ? null : bill.Amount);
        var due = form.AddDate("Next due", bill.Due, required: true);
        var repeat = form.AddChoice("Repeats", Enum.GetNames<Repeat>(), (int)bill.Repeat);
        var account = form.AddChoice("Paid from", accounts.Select(a => a.Name), IndexOf(accounts, bill.AccountId));
        var pays = form.AddChoice("What it pays", debts.Select(a => a.Name).Prepend("An expense"), IndexOf(debts, bill.ToAccountId) + 1, i => showCategory(i == 0));
        var category = form.AddSuggestions("Category", bill.Category, _data.Categories);
        showCategory = form.LastField();
        showCategory(bill.ToAccountId is null);
        form.AddCheck(() => pays() > 0 && debts[pays() - 1].Id == accounts[account()].Id ? "An account cannot pay itself." : null);
        await Save(form, bill, () => bill with
        {
            Name = name(),
            Amount = amount()!.Value,
            Due = due()!.Value,
            Day = due() == bill.Due ? bill.Day : due()!.Value.Day,
            Repeat = (Repeat)repeat(),
            AccountId = accounts[account()].Id,
            ToAccountId = pays() == 0 ? null : debts[pays() - 1].Id,
            Category = pays() == 0 ? category() : "",
        }, bill.Name, "Payments you already recorded are kept.");
    }

    private async void OnPayBill(object sender, RoutedEventArgs e)
    {
        var bill = (Bill)((FrameworkElement)sender).Tag;
        var form = new FormDialog(_shell, $"Pay {bill.Name}");
        var amount = form.AddNumber("Amount", bill.Amount);
        var date = form.AddDate("Date paid", _today, required: true);
        form.AddCheck(() => date() > _today ? "The date is in the future." : null);
        if (await form.ShowAsync() == ContentDialogResult.Primary
            && _shell.Try(() => _shell.Data.PayBill(bill, bill.Payment(Guid.CreateVersion7(), date()!.Value) with { Amount = amount()!.Value })))
        {
            Refresh();
        }
    }

    private async Task Edit(SavingsGoal goal, bool isNew = false)
    {
        var form = new FormDialog(_shell, isNew ? "New savings goal" : "Edit savings goal", canDelete: !isNew);
        var name = form.AddText("Name", goal.Name, required: true);
        var setAside = _data.SavedFor(goal) - goal.Saved;
        var saved = form.AddNumber("Saved so far", goal.Saved + setAside, allowZero: true);
        var target = form.AddNumber("Target", isNew ? null : goal.Target);
        var share = form.AddNumber("Set aside from each income, in percent", goal.Share, required: false, allowZero: true);
        form.AddCheck(() => (share() ?? 0) + _data.Goals.Where(g => g.Id != goal.Id).Sum(g => g.Share ?? 0) > 100
            ? "Your goals together would take more than 100% of each income." : null);
        await Save(form, goal, () => new SavingsGoal(goal.Id, name(), saved()!.Value - setAside, target()!.Value) { Share = share() }, goal.Name,
            "What you set aside for it is deleted too. Your account balances stay the same.");
    }

    private async Task Edit(Holding holding, bool isNew = false)
    {
        var accounts = _data.Accounts.Where(a => a.Kind == AccountKind.Investment).ToList();
        var form = new FormDialog(_shell, isNew ? "New holding" : "Edit holding", canDelete: !isNew);
        var name = form.AddText("Name", holding.Name, required: true);
        var account = form.AddChoice("Account", accounts.Select(a => a.Name), IndexOf(accounts, holding.AccountId));
        var units = form.AddNumber("Units", isNew ? null : holding.Units, decimals: 8);
        var price = form.AddNumber("Price per unit", isNew ? null : holding.Price, decimals: 4, allowZero: true);
        await SaveWith(form, holding, () =>
        {
            var next = new Holding(holding.Id, accounts[account()].Id, name(), units()!.Value, price()!.Value);
            _shell.Data.Save(next);
            if (isNew || next.Price != holding.Price) _shell.Data.SavePrice(next, _today, next.Price);
            _holdingId = next.Id;
        }, holding.Name, "Its purchases, sales, and price history are deleted too. Transfers you recorded are kept.");
    }

    private Holding? ShownHolding => _data.Holdings.FirstOrDefault(h => h.Id == _holdingId);

    private void OnHoldingClicked(object sender, ItemClickEventArgs e) => ShowHolding(((HoldingLine)e.ClickedItem).Holding.Id);

    /// <summary>Shows the purchases and prices of one holding below the list.</summary>
    private void ShowHolding(Guid id)
    {
        _holdingId = id;
        _shell.NotePlace();
        ShowHolding();
        UpdateLayout(); // A card that was hidden has no place to scroll to yet.
        HoldingCard.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0 });
    }

    private void ShowHolding()
    {
        HoldingCard.Visibility = Display.VisibleIf(ShownHolding is not null);
        if (ShownHolding is not { } holding) return;
        var prices = _data.Prices.Where(p => p.HoldingId == holding.Id).ToList();
        var line = _data.HoldingLines.First(h => h.Holding.Id == holding.Id);
        var unknown = _data.UnitsWithoutPurchase(holding);
        HoldingCard.Title = holding.Name;
        HoldingCard.Detail = $"{Display.Units(holding.Units)} at {Display.UnitPrice(holding.Price)}";
        SellButton.IsEnabled = holding.Units > 0;
        CostText.Text = line.Cost is { } cost
            ? $"Cost {cost:C2}, worth {holding.Value:C2}, a {(line.Gain < 0 ? "loss" : "gain")} of {Math.Abs(line.Gain!.Value):C2}"
            : unknown > 0 ? $"{Display.Units(unknown)} of the units have no recorded purchase, so the gain is not known."
            : "The purchases and sales do not add up to the units you have, so the gain is not known.";
        PriceChart.Show(prices.Select(p => new DatedAmount(p.Date, p.Price)).ToList(), $"Price of {holding.Name}", fromZero: false);
        PriceChart.Visibility = Display.VisibleIf(prices.Count > 1);
        NoTrades.Visibility = Display.VisibleIf(!Fill(TradeList, _data.Trades.Where(t => t.HoldingId == holding.Id).OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).ToList()));
        NoPrices.Visibility = Display.VisibleIf(!Fill(PriceList, prices.AsEnumerable().Reverse().ToList()));
    }

    private async void OnEditHolding(object sender, RoutedEventArgs e) => await Edit(ShownHolding!);

    private async void OnAddTrade(object sender, RoutedEventArgs e) => await Edit(NewTrade(isSale: false), isNew: true);

    private async void OnAddSale(object sender, RoutedEventArgs e) => await Edit(NewTrade(isSale: true), isNew: true);

    private HoldingTrade NewTrade(bool isSale) => new(Guid.CreateVersion7(), _holdingId!.Value, _today, 0, ShownHolding!.Price) { IsSale = isSale };

    private async void OnTradeClicked(object sender, ItemClickEventArgs e) => await Edit((HoldingTrade)e.ClickedItem);

    private async Task Edit(HoldingTrade trade, bool isNew = false)
    {
        var holding = _data.Holdings.First(h => h.Id == trade.HoldingId);
        var accounts = _data.Accounts.Where(a => a.Id != holding.AccountId && !a.IsDebt).ToList();
        var payment = _data.Transactions.FirstOrDefault(t => t.Id == trade.TransactionId);
        var kind = trade.IsSale ? "sale" : "purchase";
        var canDelete = !isNew && holding.Units >= trade.Change; // Units that were sold since cannot disappear.
        var form = new FormDialog(_shell, isNew ? $"New {kind} of {holding.Name}" : $"Edit {kind}", canDelete);
        var units = form.AddNumber("Units", isNew ? null : trade.Units, decimals: 8);
        var price = form.AddNumber("Price per unit", trade.Price == 0 ? null : trade.Price, decimals: 4);
        var fees = form.AddNumber("Fees", trade.Fees == 0 ? null : trade.Fees, required: false, allowZero: true);
        var date = form.AddDate("Date", trade.Date, required: true);
        var account = form.AddChoice(trade.IsSale ? "Paid into" : "Paid from", accounts.Select(a => a.Name).Prepend("Do not record a transfer"),
            IndexOf(accounts, trade.IsSale ? payment?.ToAccountId : payment?.AccountId) + 1);

        // Someone who already entered what they own can still fill in when they bought it.
        var free = _data.UnitsWithoutPurchase(holding) + (trade.WasCounted ? trade.Units : 0);
        var counted = !trade.IsSale && free > 0
            ? form.AddCheckBox($"These are part of the {Display.Units(holding.Units)} units I already entered", trade.WasCounted) : () => false;
        HoldingTrade Read() => trade with
        {
            Units = units()!.Value,
            Price = price()!.Value,
            Fees = fees() ?? 0,
            Date = date()!.Value,
            WasCounted = counted(),
        };
        form.AddCheck(() => date() > _today ? "The date is in the future." : null);
        form.AddCheck(() => counted() && units() > free ? $"Only {Display.Units(free)} units have no recorded purchase." : null);
        form.AddCheck(() => holding.Units - trade.Change * (isNew ? 0 : 1) + Read().Change < 0 ? "You do not have that many units." : null);
        form.AddCheck(() => account() > 0 && Read().Total <= 0 ? "The fees are more than the sale." : null);
        await SaveWith(form, trade, () =>
        {
            var next = Read();
            var other = account() == 0 ? (Guid?)null : accounts[account() - 1].Id;
            _shell.Data.SaveTrade(next, other is not { } id ? null : new Transaction(
                payment?.Id ?? Guid.CreateVersion7(), next.Date, $"{next.Kind} {holding.Name}", TransactionKind.Transfer, next.Total,
                next.IsSale ? holding.AccountId : id)
            {
                ToAccountId = next.IsSale ? id : holding.AccountId,
            });
        }, $"this {kind}", payment is null ? "The units you own change to match." : "The units you own change to match, and its transfer is deleted.");
    }

    private async void OnUpdatePrice(object sender, RoutedEventArgs e) => await EditPrice(null);

    private async void OnPriceClicked(object sender, ItemClickEventArgs e) => await EditPrice((HoldingPrice)e.ClickedItem);

    private async Task EditPrice(HoldingPrice? known)
    {
        var holding = ShownHolding!;
        var form = new FormDialog(_shell, known is null ? "Update price" : "Edit price", canDelete: known is not null);
        var price = form.AddNumber("Price per unit", known?.Price ?? holding.Price, decimals: 4, allowZero: true);
        var date = form.AddDate("Date", known?.Date ?? _today, required: true);
        form.AddCheck(() => date() > _today ? "The date is in the future." : null);
        await SaveWith(form, known ?? new HoldingPrice(Guid.Empty, holding.Id, _today, 0), 
            () => _shell.Data.SavePrice(holding, date()!.Value, price()!.Value, known), "this price");
    }

    private async Task Save(FormDialog form, IRecord record, Func<IRecord> edited, string name, string deleteNote = "This cannot be undone.")
    {
        if (await form.EditAsync(record, edited, name, deleteNote)) Refresh();
    }

    private async Task SaveWith(FormDialog form, IRecord record, Action save, string name, string deleteNote = "This cannot be undone.")
    {
        if (await form.EditAsync(record, save, name, deleteNote)) Refresh();
    }

    private static int IndexOf(IReadOnlyList<Account> accounts, Guid? id) => accounts.ToList().FindIndex(a => a.Id == id);
}
