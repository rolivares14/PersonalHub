using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Projects;

namespace PersonalHub.App.Views;

/// <summary>The personal journal. Each project's coding journal is on the Projects page.</summary>
public sealed partial class JournalPage : Page, IRecordPage
{
    private MainWindow _shell = null!;
    private IReadOnlyList<JournalEntry> _entries = [];

    public JournalPage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        NothingYet.Show(NavigationCatalog.Find(NavigationCatalog.JournalKey)!);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Reload();
    }

    public async void Open(IRecord record)
    {
        if (record is JournalEntry entry) await Edit(entry, isNew: false);
    }

    private void Reload()
    {
        _entries = _shell.Data.Projects().PersonalJournal;
        NothingYet.Visibility = Display.VisibleIf(_entries.Count == 0);
        Filled.Visibility = Display.VisibleIf(_entries.Count > 0);
        ShowEntries();
    }

    private void ShowEntries()
    {
        var query = EntrySearch.Text.Trim();
        bool Matches(string text) => text.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        Entries.Show(_entries.Where(j => Matches(j.Title) || Matches(j.Text)).ToList(), "No entries match.");
    }

    private async Task Edit(JournalEntry entry, bool isNew)
    {
        if (await JournalView.EditAsync(_shell, entry, isNew)) Reload();
    }

    private async void OnNewEntry(object sender, RoutedEventArgs e) =>
        await Edit(new(Guid.CreateVersion7(), DateOnly.FromDateTime(DateTime.Now), ""), isNew: true);

    private async void OnEntryOpened(object? sender, JournalEntry entry) => await Edit(entry, isNew: false);

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ShowEntries();

    private void OnSampleChanged(object? sender, EventArgs e) => Reload();
}
