using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Search;

namespace PersonalHub.App.Views;

public sealed partial class SearchPage : Page, IPlacePage
{
    private MainWindow _shell = null!;
    private RecordSearch? _search;

    public SearchPage()
    {
        InitializeComponent();
        Prompt.Show(NavigationCatalog.Find(NavigationCatalog.SearchKey)!);
        Loaded += (_, _) => QueryBox.Focus(FocusState.Programmatic);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        _search = _shell.NewSearch();
        Show(_shell.LastSearch);
    }

    public object Place => QueryBox.Text;

    public void GoTo(object place) => Show((string)place);

    public void Show(string query)
    {
        QueryBox.Text = query;
        QueryBox.Select(query.Length, 0);
        ShowResults();
    }

    private void OnSampleChanged(object? sender, EventArgs e)
    {
        _search = _shell.NewSearch();
        ShowResults();
    }

    private void OnQueryChanged(object sender, TextChangedEventArgs e) => ShowResults();

    private void ShowResults()
    {
        if (_search is null) return;

        // Remembered so that going back from a result shows the same list.
        _shell.LastSearch = QueryBox.Text;
        var query = QueryBox.Text.Trim();
        var groups = _search.Find(query);
        Prompt.Visibility = Display.VisibleIf(query.Length == 0);
        ResultCard.Visibility = Display.VisibleIf(query.Length > 0);
        NoResults.Text = $"Nothing matches \"{query}\".";
        NoResults.Visibility = Display.VisibleIf(groups.Count == 0);
        ResultSource.Source = groups;
        ResultList.ItemsSource = ResultSource.View;
    }

    private void OnResultClicked(object sender, ItemClickEventArgs e) => _shell.Open(((SearchResult)e.ClickedItem).Record);
}
