using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core.Finance;

namespace PersonalHub.App.Controls;

/// <summary>Compares an account with a bank statement: tick what is on it until nothing is left over.</summary>
public sealed partial class StatementDialog : ContentDialog
{
    private readonly FinanceSnapshot _data;
    private readonly Account _account;
    private readonly DateOnly _today;
    private readonly CalendarDatePicker _date = new() { Header = "Statement date" };
    private readonly TextBox _balance;
    private readonly StackPanel _list = new();
    private readonly TextBlock _none = new() { Text = "No transactions to tick up to that day.", Style = (Style)Application.Current.Resources["HubSecondaryTextStyle"] };
    private readonly TextBlock _result = new() { TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox _correct = new() { Content = "Add the difference as a correction" };
    private readonly HashSet<Guid> _ticked = [];
    private IReadOnlyList<StatementEntry> _entries = [];

    public StatementDialog(MainWindow shell, FinanceSnapshot data, Account account, DateOnly today)
    {
        shell.Prepare(this);
        (_data, _account, _today) = (data, account, today);
        var last = data.LastCheck(account);
        Title = $"Check {account.Name}";
        PrimaryButtonText = "Save";
        SecondaryButtonText = last is null ? "" : "Undo last check";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        _balance = new TextBox { Header = account.IsDebt ? "You owed, on the statement" : "Balance on the statement" };
        _date.Date = today.ToDateTime(TimeOnly.MinValue);
        _date.MaxDate = today.ToDateTime(TimeOnly.MinValue);
        _date.DateChanged += (_, _) => ShowEntries();
        _balance.TextChanged += (_, _) => ShowResult();
        _correct.Click += (_, _) => ShowResult();
        AutomationProperties.SetAutomationId(_result, "StatementResult");

        var layout = new StackPanel { Width = 440, Spacing = 12 };
        layout.Children.Add(new TextBlock
        {
            Text = last is null
                ? "Tick everything that is on your statement."
                : $"Tick everything that is on your statement. This account last matched on {last.Date:MMM d, yyyy}, so older transactions you ticked are not listed.",
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["HubSecondaryTextStyle"],
        });
        var top = new Grid { ColumnSpacing = 12 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_balance, 1);
        top.Children.Add(_date);
        top.Children.Add(_balance);
        layout.Children.Add(top);
        layout.Children.Add(new ScrollViewer { Content = _list, MaxHeight = 280 });
        layout.Children.Add(_none);
        layout.Children.Add(_result);
        layout.Children.Add(_correct);
        Content = layout;
        ShowEntries();
    }

    /// <summary>The finished check.</summary>
    public StatementCheck Check => new(Guid.CreateVersion7(), _account.Id, Date, Balance ?? 0)
    {
        Transactions = _entries.Where(e => _ticked.Contains(e.Transaction.Id)).Select(e => e.Transaction.Id).ToList(),
    };

    /// <summary>The transaction that makes up for the difference, when that was asked for.</summary>
    public Transaction? Correction => _correct.IsChecked == true && Difference is { } difference && difference != 0
        ? new(Guid.CreateVersion7(), Date, "Balance correction", difference > 0 ? TransactionKind.Income : TransactionKind.Expense, Math.Abs(difference), _account.Id)
        {
            Category = "Balance correction",
        }
        : null;

    private DateOnly Date => _date.Date is { } date ? DateOnly.FromDateTime(date.LocalDateTime) : _today;

    /// <summary>The statement's balance as the app counts it, so negative for money owed.</summary>
    private decimal? Balance => decimal.TryParse(_balance.Text, NumberStyles.Currency, CultureInfo.CurrentCulture, out var number)
        ? Math.Round(_account.IsDebt ? -number : number, 2, MidpointRounding.AwayFromZero)
        : null;

    /// <summary>What the statement has that the ticked transactions do not.</summary>
    private decimal? Difference =>
        Balance - _data.CheckedBalance(_account) - _entries.Where(e => _ticked.Contains(e.Transaction.Id)).Sum(e => e.Amount);

    private void ShowEntries()
    {
        _entries = _data.NotChecked(_account, Date);
        _list.Children.Clear();
        foreach (var entry in _entries)
        {
            var text = new Grid { Width = 380, ColumnSpacing = 12 };
            text.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            text.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            text.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock[] cells =
            [
                new() { Text = Display.DayAndMonth(entry.Transaction.Date) },
                new() { Text = entry.Transaction.Payee, TextTrimming = TextTrimming.CharacterEllipsis },
                new() { Text = Display.Money(entry.Amount) },
            ];
            for (var i = 0; i < cells.Length; i++)
            {
                Grid.SetColumn(cells[i], i);
                text.Children.Add(cells[i]);
            }

            var box = new CheckBox { Content = text, IsChecked = _ticked.Contains(entry.Transaction.Id) };
            AutomationProperties.SetName(box, entry.ToString());
            box.Click += (_, _) =>
            {
                if (box.IsChecked == true) _ticked.Add(entry.Transaction.Id);
                else _ticked.Remove(entry.Transaction.Id);
                ShowResult();
            };
            _list.Children.Add(box);
        }

        _none.Visibility = Display.VisibleIf(_entries.Count == 0);
        ShowResult();
    }

    private void ShowResult()
    {
        var difference = Difference;
        var isOff = difference is not (null or 0);
        _result.Text = difference switch
        {
            null => "Enter the balance to compare.",
            0 => "Everything matches.",
            > 0 and var more => $"The statement has {more:C2} more. Look for income that is missing here, or something ticked by mistake.",
            var less => $"The statement has {-less:C2} less. Look for spending that is missing here, or something not ticked yet.",
        };
        _correct.Visibility = Display.VisibleIf(isOff);
        IsPrimaryButtonEnabled = difference is not null && (!isOff || _correct.IsChecked == true);
    }
}
