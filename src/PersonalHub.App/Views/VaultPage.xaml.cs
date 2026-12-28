using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Vault;

namespace PersonalHub.App.Views;

public sealed record DocumentRow(VaultDocument Document, string Folder, string FoundIn)
{
    /// <summary>Says which file the search words are in, when that is why the document is listed.</summary>
    public string Detail => FoundIn.Length > 0 ? $"{Display.DocumentDetail(Folder, Document.TagText)} \u00B7 In {FoundIn}" : Display.DocumentDetail(Folder, Document.TagText);

    public override string ToString() => Document.Title;
}

/// <summary>The library on the left, and tabs on the right: the document list first, then each open document.</summary>
public sealed partial class VaultPage : Page, IRecordPage, IPlacePage
{
    private const long LargestText = 5 * 1024 * 1024;

    private MainWindow _shell = null!;
    private VaultSnapshot _data = VaultSnapshot.Empty;
    private DateOnly _today;
    private bool _isReloading;

    public VaultPage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        NothingYet.Show(NavigationCatalog.Find(NavigationCatalog.VaultKey)!);
    }

    private IEnumerable<DocumentView> OpenDocuments =>
        OpenTabs.TabItems.OfType<TabViewItem>().Select(t => t.Content).OfType<DocumentView>();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        _shell.DataClosing += OnDataClosing;
        SampleNotice.Attach(_shell);
        Reload();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _shell.DataClosing -= OnDataClosing;
        CloseDocuments();
    }

    /// <summary>Document is null while the list shows, and File is set while one of its PDFs does.</summary>
    private sealed record Spot(LibraryFilter? Filter, Guid? Document, Guid? File);

    public object Place
    {
        get
        {
            var content = (OpenTabs.SelectedItem as TabViewItem)?.Content;
            var file = (content as PdfView)?.File;
            return new Spot((LibraryList.SelectedItem as LibraryEntry)?.Filter, file?.DocumentId ?? (content as DocumentView)?.Document.Id, file?.Id);
        }
    }

    public void GoTo(object place)
    {
        var spot = (Spot)place;
        if (LibraryList.Items.OfType<LibraryEntry>().FirstOrDefault(entry => entry.Filter == spot.Filter) is { } entry) LibraryList.SelectedItem = entry;
        if (spot.Document is not { } id)
        {
            OpenTabs.SelectedItem = ListTab;
        }
        else if (_data.Documents.FirstOrDefault(d => d.Id == id) is { } document)
        {
            var file = _shell.Data.AttachmentsOf(document).FirstOrDefault(f => f.Id == spot.File);
            if (file is not null) OpenPdf(file);
            else if (spot.File is null) OpenDocument(document);
        }
    }

    private void OnOpenTabChanged(object sender, SelectionChangedEventArgs e) => _shell?.NotePlace();

    private void OnDataClosing(object? sender, EventArgs e) => CloseDocuments();

    private void CloseDocuments()
    {
        foreach (var view in OpenDocuments.ToList())
        {
            view.Saved -= OnDocumentSaved;
            view.Save();
        }

        while (OpenTabs.TabItems.Count > 1)
        {
            CloseTab((TabViewItem)OpenTabs.TabItems[1]);
        }
    }

    private void CloseTab(TabViewItem tab)
    {
        (tab.Content as DocumentView)?.Save();
        (tab.Content as PdfView)?.Close();
        OpenTabs.TabItems.Remove(tab);
    }

    private void OnSampleChanged(object? sender, EventArgs e) => Reload();

    /// <summary>Reads the records again. The chosen view and the open documents stay as they are.</summary>
    private void Reload(LibraryFilter? show = null)
    {
        _today = DateOnly.FromDateTime(DateTime.Now);
        _data = _shell.Data.Vault();
        var isEmpty = _data.Documents.Count == 0 && _data.Folders.Count == 0;
        NothingYet.Visibility = Display.VisibleIf(isEmpty);
        Filled.Visibility = Display.VisibleIf(!isEmpty);

        var filter = show ?? (LibraryList.SelectedItem as LibraryEntry)?.Filter;
        _isReloading = true;
        var library = _data.Library(_today);
        var entries = library.SelectMany(g => g).ToList();
        LibrarySource.Source = library;
        LibraryList.ItemsSource = LibrarySource.View;
        LibraryPicker.ItemsSource = entries;
        LibraryList.SelectedItem = LibraryPicker.SelectedItem = entries.FirstOrDefault(entry => entry.Filter == filter) ?? entries[0];
        _isReloading = false;
        ShowDocuments();
    }

    private void OnLibraryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isReloading) return;
        LibraryPicker.SelectedItem = LibraryList.SelectedItem;
        ShowDocuments();
        _shell.NotePlace();
    }

    private void OnPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReloading && LibraryPicker.SelectedItem is { } entry)
        {
            LibraryList.SelectedItem = entry;
            OpenTabs.SelectedItem = ListTab;
        }
    }

    // Clicking the entry that is already selected still brings its list back to the front.
    private void OnLibraryClicked(object sender, ItemClickEventArgs e) => OpenTabs.SelectedItem = ListTab;

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ShowDocuments();

    private void ShowDocuments()
    {
        if (LibraryList.SelectedItem is not LibraryEntry entry)
        {
            return;
        }

        var query = DocumentSearch.Text.Trim();
        var files = query.Length == 0 ? [] : _shell.Data.FileTexts();
        var foundIn = files.Where(f => query.Length > 0 && f.Matches(query)).ToLookup(f => f.File.DocumentId, f => f.File.Name);
        var documents = _data.Find(entry.Filter, query, _today, files);
        ListTab.Header = entry.Title;
        DocumentList.ItemsSource = documents.Select(d => new DocumentRow(d, _data.FolderName(d.FolderId), string.Join(", ", foundIn[d.Id]))).ToList();
        NoDocuments.Text = entry.Count == 0 ? "Nothing here yet." : "No documents match.";
        NoDocuments.Visibility = Display.VisibleIf(documents.Count == 0);
        EditFolderButton.Visibility = Display.VisibleIf(entry.Filter.View == LibraryView.Folder);
    }

    private void OnDocumentClicked(object sender, ItemClickEventArgs e) => OpenDocument(((DocumentRow)e.ClickedItem).Document);

    public void Open(IRecord record)
    {
        var file = record as Attachment;
        if (_data.Documents.FirstOrDefault(d => d.Id == (file?.DocumentId ?? record.Id)) is not { } document) return;
        var view = OpenDocument(document);
        if (file is null) return;
        view.ShowFiles();
        if (file.IsPdf && File.Exists(_shell.Data.FileOf(file))) OpenPdf(file);
    }

    private DocumentView OpenDocument(VaultDocument document)
    {
        var tab = OpenTabs.TabItems.OfType<TabViewItem>()
            .FirstOrDefault(t => t.Content is DocumentView view && view.Document.Id == document.Id);
        if (tab is null)
        {
            var view = new DocumentView(_shell, document, _data.FolderTree());
            tab = new TabViewItem
            {
                Header = document.Title,
                IconSource = new FontIconSource { Glyph = "\uE8A5" },
                Content = view,
            };
            view.Saved += OnDocumentSaved;
            view.Deleted += (_, _) =>
            {
                OpenTabs.TabItems.Remove(tab);
                CloseRemovedPdfs();
                Reload();
            };
            view.FileRemoved += (_, _) => CloseRemovedPdfs();
            view.LinkClicked += (_, linked) => OpenDocument(linked);
            view.PdfClicked += (_, file) => OpenPdf(file);
            OpenTabs.TabItems.Add(tab);
        }

        OpenTabs.SelectedItem = tab;
        return (DocumentView)tab.Content;
    }

    private void OpenPdf(Attachment file)
    {
        var tab = OpenTabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Content is PdfView view && view.File.Id == file.Id);
        if (tab is null)
        {
            tab = new TabViewItem { Header = file.Name, IconSource = new FontIconSource { Glyph = "\uEA90" }, Content = new PdfView(_shell, file) };
            OpenTabs.TabItems.Add(tab);
        }

        OpenTabs.SelectedItem = tab;
    }

    private void CloseRemovedPdfs()
    {
        var files = _shell.Data.FileTexts().Select(f => f.File.Id).ToHashSet();
        foreach (var tab in OpenTabs.TabItems.OfType<TabViewItem>().Where(t => t.Content is PdfView view && !files.Contains(view.File.Id)).ToList())
        {
            CloseTab(tab);
        }
    }

    private void OnDocumentSaved(object? sender, EventArgs e)
    {
        foreach (var tab in OpenTabs.TabItems.OfType<TabViewItem>())
        {
            if (tab.Content is DocumentView view) tab.Header = view.Document.Title;
        }

        Reload();
    }

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args) => CloseTab(args.Tab);

    /// <summary>New documents go into the folder that is open, or the inbox.</summary>
    private VaultDocument NewDocument(string title, string text = "") => new(Guid.CreateVersion7(), title)
    {
        FolderId = (LibraryList.SelectedItem as LibraryEntry)?.Filter.FolderId,
        Created = DateTime.Now,
        Edited = DateTime.Now,
        Text = text,
    };

    private void OnNewDocument(object sender, RoutedEventArgs e)
    {
        var document = NewDocument("Untitled");
        if (!_shell.Try(() => _shell.Data.Save(document))) return;
        Reload();
        var view = OpenDocument(document);
        view.Loaded += (_, _) => view.FocusTitle();
    }

    private async void OnImport(object sender, RoutedEventArgs e)
    {
        var paths = await _shell.PickFilesAsync();
        if (paths.Count == 0) return;
        VaultDocument? last = null;
        _shell.Try(() =>
        {
            foreach (var path in paths) last = Import(path);
        });
        Reload();
        _shell.ReadNewFiles();
        if (paths.Count != 1 || last is null) return;
        OpenDocument(last);
        if (_shell.Data.AttachmentsOf(last).FirstOrDefault() is { IsPdf: true } pdf) OpenPdf(pdf);
    }

    /// <summary>Text files become documents you can edit. Anything else is attached to a new document.</summary>
    private VaultDocument Import(string path)
    {
        var title = Path.GetFileNameWithoutExtension(path);
        var kind = new FileInfo(path).Length > LargestText ? "" : Path.GetExtension(path).ToLowerInvariant();
        if (kind is ".txt" or ".md" or ".rtf")
        {
            var content = File.ReadAllText(path);
            var body = kind switch { ".rtf" => content, ".md" => Rtf.FromOutline(content), _ => Rtf.FromPlainText(content) };
            var document = NewDocument(title, DocumentView.PlainText(body));
            _shell.Data.Save(document, new DocumentBody(document.Id, body));
            return document;
        }

        var holder = NewDocument(title);
        _shell.Data.Save(holder);
        try
        {
            _shell.Data.Attach(holder, path);
        }
        catch
        {
            _shell.Data.Delete(holder);
            throw;
        }

        return holder;
    }

    private async void OnNewFolder(object sender, RoutedEventArgs e) => await EditFolder(
        new(Guid.CreateVersion7(), "") { ParentId = (LibraryList.SelectedItem as LibraryEntry)?.Filter.FolderId }, isNew: true);

    private async void OnEditFolder(object sender, RoutedEventArgs e)
    {
        if (LibraryList.SelectedItem is LibraryEntry { Filter.FolderId: { } id })
        {
            await EditFolder(_data.Folders.First(f => f.Id == id), isNew: false);
        }
    }

    private async Task EditFolder(VaultFolder folder, bool isNew)
    {
        var form = new FormDialog(_shell, isNew ? "New folder" : "Edit folder", canDelete: !isNew);
        var name = form.AddText("Name", folder.Name, required: true);

        // A folder cannot go inside itself or anything in it.
        var within = _data.FoldersWithin(folder.Id);
        var parents = _data.FolderTree().Where(f => !within.Contains(f.Folder.Id)).ToList();
        var chosen = form.AddChoice("Inside", parents.Select(f => f.Path).Prepend("No other folder"), parents.FindIndex(f => f.Folder.Id == folder.ParentId) + 1);
        Guid? Parent() => chosen() <= 0 ? null : parents[chosen() - 1].Folder.Id;
        form.AddCheck(() => _data.Folders.Any(f => f.Id != folder.Id && f.ParentId == Parent() && f.Name.Equals(name(), StringComparison.CurrentCultureIgnoreCase))
            ? "There is already a folder with that name there." : null);
        if (!await form.EditAsync(folder, () => folder with { Name = name(), ParentId = Parent() }, folder.Name, folder.ParentId is null
            ? "Its documents move to the inbox, and any subfolders are kept."
            : $"Its documents and subfolders move to \"{_data.FolderName(folder.ParentId)}\".")) return;
        Reload(new(LibraryView.Folder, FolderId: folder.Id));
        foreach (var view in OpenDocuments) view.ShowFolders(_data.FolderTree());
    }

    private void OnFilledSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isNarrow = e.NewSize.Width < 760;
        LibraryCard.Visibility = Display.VisibleIf(!isNarrow);
        LibraryPicker.Visibility = Display.VisibleIf(isNarrow);
        Filled.ColumnDefinitions[0].Width = new GridLength(isNarrow ? 0 : 220);
        Filled.ColumnSpacing = isNarrow ? 0 : 16;
        Filled.RowSpacing = isNarrow ? 16 : 0;
    }
}
