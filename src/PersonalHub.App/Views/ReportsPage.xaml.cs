using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Reports;

namespace PersonalHub.App.Views;

public sealed partial class ReportsPage : Page, IPlacePage
{
    private MainWindow? _shell;

    public ReportsPage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        _ = new CardFlow(
            Cards,
            wide: [3, 3, 3, 3, 6, 6, 6, 6],
            medium: [6, 6, 6, 6, 12, 12, 12, 12],
            narrow: [12, 12, 12, 12, 12, 12, 12, 12]);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Show();
    }

    public object Place => PeriodChoice.SelectedIndex;

    public void GoTo(object place) => PeriodChoice.SelectedIndex = (int)place;

    private void Show()
    {
        // The period is also set while the page is still being built.
        if (_shell is null) return;

        var period = (FinancePeriod)PeriodChoice.SelectedIndex;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var report = WorkspaceReport.Create(_shell.Data.Projects(), _shell.Data.Vault(), _shell.Data.Finance(), period, today);

        RangeText.Text = period == FinancePeriod.AllTime ? "Everything so far" : $"{Display.LongDate(report.From)} to {Display.LongDate(report.To)}";
        IncomeTile.Value = Display.WholeMoney(report.Income);
        SpentTile.Value = Display.WholeMoney(report.Expenses);
        NetTile.Value = Display.WholeMoney(report.Income - report.Expenses);
        OverdueTile.Value = report.OverdueTasks.ToString("N0");

        CompareText.Text = Comparison(report, period);
        CompareText.Visibility = Display.VisibleIfAny(CompareText.Text);
        SpendingList.ItemsSource = report.Spending;
        SpendingCard.IsEmpty = report.Spending.Count == 0;
        BiggestList.ItemsSource = report.Biggest;
        BiggestCard.IsEmpty = report.Biggest.Count == 0;
        ProjectList.ItemsSource = report.Projects;
        ProjectsCard.IsEmpty = report.Projects.Count == 0;

        PersonalText.Text = report.PersonalEntries.ToString("N0");
        ProjectText.Text = report.ProjectEntries.ToString("N0");
        AddedText.Text = report.DocumentsAdded.ToString("N0");
        EditedText.Text = report.DocumentsEdited.ToString("N0");
    }

    private static string Comparison(WorkspaceReport report, FinancePeriod period)
    {
        if (report.PreviousExpenses is not { } previous) return "";
        var before = period switch
        {
            FinancePeriod.ThisMonth => "the same days last month",
            FinancePeriod.LastMonth => "the month before",
            _ => "the same stretch 3 months earlier",
        };
        var change = report.Expenses - previous;
        return change == 0 ? $"Same as {before}" : $"{Math.Abs(change):C0} {(change > 0 ? "more" : "less")} than {before}";
    }

    private void OnPeriodChanged(object sender, SelectionChangedEventArgs e)
    {
        Show();
        _shell?.NotePlace();
    }

    private void OnSampleChanged(object? sender, EventArgs e) => Show();

    private void OnTileOpened(object? sender, EventArgs e) => _shell?.Navigate(((StatTile)sender!).Target);

    private void OnLineClicked(object sender, ItemClickEventArgs e)
    {
        if (((ReportLine)e.ClickedItem).Record is { } record) _shell?.Open(record);
    }

    private void OnExpenseClicked(object sender, ItemClickEventArgs e) => _shell?.Open(((TransactionLine)e.ClickedItem).Transaction);
}
