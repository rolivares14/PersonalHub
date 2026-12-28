using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core.Calendar;
using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Projects;

namespace PersonalHub.App.Views;

public sealed partial class DashboardPage : Page, IRefreshPage
{
    private MainWindow? _shell;

    public DashboardPage()
    {
        InitializeComponent();
        _ = new CardFlow(
            Cards,
            wide: [3, 3, 3, 3, 5, 3, 4, 5, 4, 3],
            medium: [6, 6, 6, 6, 12, 5, 7, 12, 7, 5],
            narrow: [6, 6, 6, 6, 12, 12, 12, 12, 12, 12]);
    }

    public FocusList WeekFocus { get; private set; } = new([]);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Refresh();
    }

    public void Refresh()
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);

        GreetingText.Text = Greeting.For(TimeOnly.FromDateTime(now));
        DateText.Text = now.ToString("dddd, MMMM d, yyyy");
        var store = _shell!.Data;
        Show(store.Dashboard(today));
        ShowSteps();

        var month = new CalendarMonth(today, today, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek, store.Projects(), store.Finance(), store.Reminders());
        WeekDays.ItemsSource = month.Days.Chunk(7).First(w => w.Any(d => d.IsToday));
        WeekText.Text = Display.Month(today);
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
        NothingComing.Visibility = Display.VisibleIf(data.ComingUp.Count == 0);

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
            AutomationProperties.SetName(SavingsRing, $"Saved {goal.Percent:0}%");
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

    private void ShowSteps()
    {
        var (fitness, today) = (_shell!.Data.Fitness(), DateOnly.FromDateTime(DateTime.Now));
        StepsRing.Value = fitness.StepPercent(today);
        AutomationProperties.SetName(StepsRing, $"{StepsRing.Value:0}% of today's step goal");
        StepsText.Text = fitness.StepsOn(today).ToString("N0");
        StepsGoal.Text = $"of {fitness.Plan.StepGoal:N0}";
    }

    private async void OnLogSteps(object sender, RoutedEventArgs e)
    {
        if (await FitnessForms.EditDayAsync(_shell!, DateOnly.FromDateTime(DateTime.Now))) ShowSteps();
    }

    private void OnOpenFitness(object sender, RoutedEventArgs e) => _shell?.Navigate(NavigationCatalog.FitnessKey);

    private void OnSampleChanged(object? sender, EventArgs e) => Refresh();

    private void OnTileOpened(object? sender, EventArgs e) => _shell?.Navigate(((StatTile)sender!).Target);
}
