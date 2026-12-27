using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Projects;

namespace PersonalHub.App.Views;

public sealed partial class DashboardPage : Page
{
    private MainWindow? _shell;

    public DashboardPage()
    {
        InitializeComponent();
        _ = new CardFlow(
            Cards,
            wide: [3, 3, 3, 3, 6, 6, 5, 4, 3],
            medium: [6, 6, 6, 6, 12, 12, 12, 6, 6],
            narrow: [12, 12, 12, 12, 12, 12, 12, 12, 12]);
    }

    public FocusList WeekFocus { get; private set; } = new([]);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Refresh();
    }

    private void Refresh()
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);

        GreetingText.Text = Greeting.For(TimeOnly.FromDateTime(now));
        DateText.Text = now.ToString("dddd, MMMM d, yyyy");
        var data = _shell!.Data.Dashboard(today);
        Show(data);
    }

    private void Show(DashboardSnapshot data)
    {
        ProjectsTile.Value = data.ActiveProjects.ToString("N0");
        TasksTile.Value = data.OpenTasks.ToString("N0");
        NetWorthTile.Value = data.NetWorth.ToString("C0");
        DocumentsTile.Value = data.Documents.ToString("N0");

        WeekFocus = new FocusList(data.Focus);
        WeekFocus.Ticked += OnFocusTicked;
        FocusCard.IsEmpty = data.Focus.Count == 0;

        ComingUpList.ItemsSource = data.ComingUp;
        ComingUpCard.IsEmpty = data.ComingUp.Count == 0;

        SpendingCard.IsEmpty = data.Spending.Count == 0;
        SpendingCard.Detail = SpendingCard.IsEmpty ? "" : "Last 30 days, running total";
        SpendingTotal.Text = Display.Money(data.TotalSpending);
        SpendingChange.Text = data.SpendingChange switch
        {
            null => "",
            < 0 and var change => $"\u25BC {-change:P1} less than the 30 days before",
            > 0 and var change => $"\u25B2 {change:P1} more than the 30 days before",
            _ => "Same as the 30 days before",
        };
        SpendingChart.Show(data.CumulativeSpending(), "Running total of spending");

        AccountsList.ItemsSource = data.Accounts;
        AccountsCard.IsEmpty = data.Accounts.Count == 0;

        SavingsCard.IsEmpty = data.SavingsGoal is null;
        if (data.SavingsGoal is { } goal)
        {
            SavingsName.Text = goal.Name;
            SavingsRing.Value = goal.Percent;
            SavingsPercent.Text = $"{goal.Percent:0}%";
            SavingsAmount.Text = $"{goal.Saved:C0} of {goal.Target:C0}";
        }

        Bindings.Update();
    }

    private void OnFocusTicked(object? sender, FocusItem item)
    {
        if (_shell is null || _shell.Data.Projects().Tasks.FirstOrDefault(t => t.Id == item.Id) is not { } task)
        {
            return;
        }

        _shell.Try(() => _shell.Data.Save(task with { Status = item.IsDone ? ProjectTaskStatus.Done : ProjectTaskStatus.ToDo }));
        TasksTile.Value = _shell.Data.Projects().OpenTasks.ToString("N0");
    }

    private void OnSampleChanged(object? sender, EventArgs e) => Refresh();

    private void OnTileOpened(object? sender, EventArgs e) => _shell?.Navigate(((StatTile)sender!).Target);
}
