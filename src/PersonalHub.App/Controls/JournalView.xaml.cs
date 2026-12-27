using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core.Projects;

namespace PersonalHub.App.Controls;

/// <summary>A list of journal entries that open when clicked. Used for the personal journal and for each project's own.</summary>
public sealed partial class JournalView : UserControl
{
    public JournalView() => InitializeComponent();

    public event EventHandler<JournalEntry>? EntryOpened;

    public void Show(IReadOnlyList<JournalEntry> entries, string emptyText)
    {
        EntryList.ItemsSource = entries;
        NothingText.Text = emptyText;
        NothingText.Visibility = Display.VisibleIf(entries.Count == 0);
    }

    /// <summary>Opens the form for an entry. Returns whether anything changed.</summary>
    public static Task<bool> EditAsync(MainWindow shell, JournalEntry entry, bool isNew)
    {
        var form = new FormDialog(shell, isNew ? "New journal entry" : "Edit journal entry", canDelete: !isNew);
        var title = form.AddText("Title", entry.Title, required: true);
        var date = form.AddDate("Date", entry.Date, required: true);
        var text = form.AddText("Entry", entry.Text, multiline: true);

        // A new entry belongs to the journal it was started from. A saved one can be moved.
        var projects = shell.Data.Projects().Projects;
        var place = projects.ToList().FindIndex(p => p.Id == entry.ProjectId) + 1;
        var journal = isNew ? () => place : form.AddChoice("Journal", projects.Select(p => p.Name).Prepend("Personal"), place);
        return form.EditAsync(entry, () => entry with
        {
            Title = title(),
            Date = date()!.Value,
            ProjectId = journal() == 0 ? null : projects[journal() - 1].Id,
            Text = text(),
        }, entry.Title);
    }

    private void OnEntryClicked(object sender, ItemClickEventArgs e) => EntryOpened?.Invoke(this, (JournalEntry)e.ClickedItem);
}
