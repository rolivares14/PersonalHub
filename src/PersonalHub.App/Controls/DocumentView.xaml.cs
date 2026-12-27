using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core.Vault;
using PersonalHub.Data;

namespace PersonalHub.App.Controls;

/// <summary>One open document: an editor that saves as you type, and the document's details and attachments.</summary>
public sealed partial class DocumentView : UserControl
{
    // RichEditBox sizes are in points: 10.5 is the app's normal 14 pixel text.
    private const float BodySize = 10.5f;
    private const float Heading2Size = 15f;
    private const float Heading3Size = 12f;

    private readonly MainWindow _shell;
    private readonly HubStore _store;
    private readonly DispatcherQueueTimer _saveSoon;
    private List<VaultFolder> _folders = [];
    private string? _savedBody;
    private bool _isFilling;

    public DocumentView(MainWindow shell, VaultDocument document, IReadOnlyList<VaultFolder> folders)
    {
        _shell = shell;
        _store = shell.Data;
        Document = document;
        InitializeComponent();
        _saveSoon = DispatcherQueue.CreateTimer();
        _saveSoon.Interval = TimeSpan.FromSeconds(1);
        _saveSoon.IsRepeating = false;
        _saveSoon.Tick += (_, _) => Save();

        _isFilling = true;
        TitleBox.Text = document.Title;
        TagsBox.Text = document.TagText;
        FavoriteButton.IsChecked = document.IsFavorite;
        CreatedText.Text = Display.LongDate(document.Created);
        _isFilling = false;
        ShowFolders(folders);
        LoadBody(Editor, _store.BodyOf(document));

        // The editor settles its default formatting when it first appears, so what is saved is compared from there.
        Editor.Loaded += (_, _) =>
        {
            // This also runs each time its tab is shown again.
            if (_savedBody is not null) return;
            ColorText();
            _savedBody = BodyOf(Editor);
        };
        ActualThemeChanged += (_, _) => ColorText();
        ShowDetails();
        ShowAttachments();

        // Other tabs can rename, link, or delete documents while this one is in the background.
        Loaded += (_, _) => ShowLinks();

        // A document that only holds files shows them right away.
        if (document.Text.Length == 0 && NoAttachments.Visibility == Visibility.Collapsed) ShowFiles();
        ShowSideTab();
        ShowFormatting();
    }

    /// <summary>Raised after the document is saved.</summary>
    public event EventHandler? Saved;

    public event EventHandler? Deleted;

    /// <summary>Raised after a file is removed.</summary>
    public event EventHandler? FileRemoved;

    public event EventHandler<VaultDocument>? LinkClicked;

    public event EventHandler<Attachment>? PdfClicked;

    public VaultDocument Document { get; private set; }

    /// <summary>Reads the plain wording out of formatted text.</summary>
    public static string PlainText(string rtf)
    {
        var box = new RichEditBox();
        LoadBody(box, rtf);
        return TextOf(box);
    }

    public void ShowFiles() => SideTabs.SelectedItem = SideTabs.Items[2];

    public void FocusTitle()
    {
        TitleBox.Focus(FocusState.Programmatic);
        TitleBox.SelectAll();
    }

    public void ShowFolders(IReadOnlyList<VaultFolder> folders)
    {
        _isFilling = true;
        _folders = folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        FolderBox.ItemsSource = _folders.Select(f => f.Name).Prepend("Inbox").ToList();
        var index = _folders.FindIndex(f => f.Id == Document.FolderId);
        FolderBox.SelectedIndex = index + 1;
        if (index < 0) Document = Document with { FolderId = null };
        _isFilling = false;
    }

    /// <summary>Saves whatever has changed since the last time.</summary>
    public void Save()
    {
        _saveSoon.Stop();
        var body = BodyOf(Editor);
        var bodyChanged = _savedBody is not null && body != _savedBody;
        var title = TitleBox.Text.Trim();
        var tags = VaultDocument.ParseTags(TagsBox.Text);
        var next = Document with
        {
            Title = title.Length == 0 ? "Untitled" : title,
            FolderId = FolderBox.SelectedIndex <= 0 ? null : _folders[FolderBox.SelectedIndex - 1].Id,
            IsFavorite = FavoriteButton.IsChecked == true,
            Tags = tags.SequenceEqual(Document.Tags) ? Document.Tags : tags,
            Text = bodyChanged ? TextOf(Editor) : Document.Text,
        };
        if (!bodyChanged && next == Document)
        {
            ShowDetails();
            return;
        }

        if (bodyChanged || next.Title != Document.Title) next = next with { Edited = DateTime.Now };
        try
        {
            if (bodyChanged) _store.Save(next, new DocumentBody(next.Id, body));
            else _store.Save(next);
        }
        catch (Exception ex) when (MainWindow.IsStorageProblem(ex))
        {
            StatusText.Text = $"Not saved. {(ex.InnerException ?? ex).Message}";
            return;
        }

        Document = next;
        if (bodyChanged) _savedBody = body;
        ShowDetails();
        Saved?.Invoke(this, EventArgs.Empty);
    }

    private static void LoadBody(RichEditBox box, string rtf)
    {
        var text = box.Document;
        text.SetText(TextSetOptions.FormatRtf, rtf.Length == 0 ? Rtf.FromPlainText("") : rtf);

        // Formatted text always ends its last line, which would add an empty line each time.
        var end = text.GetRange(int.MaxValue, int.MaxValue).EndPosition;
        var last = text.GetRange(Math.Max(0, end - 1), end);
        if (end > 0 && last.Text == "\r") last.Delete(TextRangeUnit.Character, 1);

        text.ClearUndoRedoHistory();
    }

    /// <summary>Loaded text would otherwise be black, which cannot be read in dark mode.</summary>
    private void ColorText()
    {
        var color = ActualTheme == ElementTheme.Dark ? Colors.White : Colors.Black;
        Editor.Document.GetRange(0, int.MaxValue).CharacterFormat.ForegroundColor = color;
        Editor.Document.Selection.CharacterFormat.ForegroundColor = color; // An empty document has nothing else to color.
        Editor.Document.ClearUndoRedoHistory();
    }

    private static string BodyOf(RichEditBox box)
    {
        box.Document.GetText(TextGetOptions.FormatRtf, out var rtf);
        return Rtf.WithoutColors(rtf);
    }

    private static string TextOf(RichEditBox box)
    {
        box.Document.GetText(TextGetOptions.None, out var text);
        return text.TrimEnd().ReplaceLineEndings("\n");
    }

    private void ShowDetails()
    {
        StatusText.Text = $"Saved. Last edited {Display.DateAndTime(Document.Edited)}";
        WordsText.Text = Document.Words.ToString("N0");
    }

    private void SaveSoon()
    {
        StatusText.Text = "Saving\u2026";
        _saveSoon.Start();
    }

    private void OnTyped(object sender, TextChangedEventArgs e)
    {
        if (TitleBox.Text.Trim() != Document.Title) SaveSoon();
    }

    private void OnBodyChanged(object sender, RoutedEventArgs e)
    {
        if (_savedBody is not null && BodyOf(Editor) != _savedBody) SaveSoon();
    }

    private void OnFavorite(object sender, RoutedEventArgs e) => Save();

    private void OnTagsLeft(object sender, RoutedEventArgs e) => Save();

    private void OnFolderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isFilling) Save();
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (!await _shell.ConfirmAsync($"Delete \"{Document.Title}\"?", "The document and its attached files will be deleted. This cannot be undone."))
        {
            return;
        }

        _saveSoon.Stop();
        if (_shell.Try(() => _store.Delete(Document))) Deleted?.Invoke(this, EventArgs.Empty);
    }

    private void ShowLinks()
    {
        var links = _store.LinksOf(Document);
        LinkList.ItemsSource = links;
        NoLinks.Visibility = Display.VisibleIf(links.Count == 0);
    }

    private async void OnLink(object sender, RoutedEventArgs e)
    {
        var data = _store.Vault();
        var taken = _store.LinksOf(Document).Select(l => l.Document.Id).Append(Document.Id).ToHashSet();
        var others = data.Documents.Where(d => !taken.Contains(d.Id)).OrderBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (others.Count == 0)
        {
            await _shell.TellAsync("Nothing to link", "There are no other documents to link to this one.");
            return;
        }

        var form = new FormDialog(_shell, "Link a document");
        var chosen = form.AddChoice("Document", others.Select(d => $"{d.Title} ({data.FolderName(d.FolderId)})"), -1);
        if (await form.ShowAsync() != ContentDialogResult.Primary) return;
        _shell.Try(() => _store.Save(new DocumentLink(Guid.CreateVersion7(), Document.Id, others[chosen()].Id)));
        ShowLinks();
    }

    private void OnLinkClicked(object sender, ItemClickEventArgs e) => LinkClicked?.Invoke(this, ((LinkedDocument)e.ClickedItem).Document);

    private void OnRemoveLink(object sender, RoutedEventArgs e)
    {
        _shell.Try(() => _store.Delete(((LinkedDocument)((FrameworkElement)sender).Tag).Link));
        ShowLinks();
    }

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        Save();
        var name = string.Join("_", Document.Title.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        var choice = (MenuFlyoutItem)sender;
        var ending = (string)choice.Tag;
        var path = await _shell.PickNewFileAsync(name.Length == 0 ? "Document" : name, choice.Text, ending);
        if (path is null) return;
        try
        {
            File.WriteAllText(path, ending switch
            {
                ".rtf" => BodyOf(Editor),
                ".md" => Outline.ToMarkdown(Lines()),
                _ => TextOf(Editor).ReplaceLineEndings(),
            });
            StatusText.Text = $"Saved a copy as {Path.GetFileName(path)}";
        }
        catch (Exception ex) when (MainWindow.IsStorageProblem(ex))
        {
            await _shell.TellAsync("The file could not be saved", ex.Message);
        }
    }

    /// <summary>Reads the formatting back out of the editor, one line at a time.</summary>
    private List<OutlineLine> Lines()
    {
        var lines = new List<OutlineLine>();
        var end = Editor.Document.GetRange(0, int.MaxValue).EndPosition;
        for (var start = 0; start < end;)
        {
            var line = Editor.Document.GetRange(start, start);
            line.Expand(TextRangeUnit.Paragraph);
            var next = Math.Max(line.EndPosition, start + 1);

            // The end of a line can have a size of its own, so the first letter decides.
            var size = Editor.Document.GetRange(start, start + 1).CharacterFormat.Size;
            var kind = size == Heading2Size ? LineKind.LargeHeading
                : size == Heading3Size ? LineKind.SmallHeading
                : line.ParagraphFormat.ListType == MarkerType.Bullet ? LineKind.Bullet
                : line.ParagraphFormat.ListType == MarkerType.Arabic ? LineKind.Number
                : LineKind.Text;
            var runs = new List<OutlineRun>();
            for (var at = start; at < next;)
            {
                var run = Editor.Document.GetRange(at, at);
                run.Expand(TextRangeUnit.CharacterFormat);
                run.SetRange(at, Math.Clamp(run.EndPosition, at + 1, next));
                run.GetText(TextGetOptions.None, out var text);
                runs.Add(new(text.TrimEnd('\r', '\n'), run.CharacterFormat.Bold == FormatEffect.On, run.CharacterFormat.Italic == FormatEffect.On));
                at = run.EndPosition;
            }

            lines.Add(new(kind, runs));
            start = next;
        }

        return lines;
    }

    private void ShowAttachments()
    {
        var attachments = _store.AttachmentsOf(Document);
        AttachmentList.ItemsSource = attachments;
        NoAttachments.Visibility = Display.VisibleIf(attachments.Count == 0);
    }

    private async void OnAttach(object sender, RoutedEventArgs e)
    {
        var paths = await _shell.PickFilesAsync();
        _shell.Try(() =>
        {
            foreach (var path in paths) _store.Attach(Document, path);
        });
        ShowAttachments();
        _shell.ReadNewFiles();
    }

    private async void OnAttachmentClicked(object sender, ItemClickEventArgs e)
    {
        var attachment = (Attachment)e.ClickedItem;
        if (attachment.IsPdf && File.Exists(_store.FileOf(attachment))) PdfClicked?.Invoke(this, attachment);
        else await _shell.OpenElsewhereAsync(attachment);
    }

    private async void OnRemoveAttachment(object sender, RoutedEventArgs e)
    {
        var attachment = (Attachment)((FrameworkElement)sender).Tag;
        if (await _shell.ConfirmAsync($"Remove \"{attachment.Name}\"?", "PersonalHub's copy of the file will be deleted. This cannot be undone.", "Remove"))
        {
            _shell.Try(() => _store.Delete(attachment));
            ShowAttachments();
            FileRemoved?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void SetSize(ITextRange range, float size)
    {
        range.CharacterFormat.Size = size;
        range.CharacterFormat.Bold = size == BodySize ? FormatEffect.Off : FormatEffect.On;
    }

    private static void SetList(ITextRange range, MarkerType type)
    {
        range.ParagraphFormat.ListType = type;
        range.ParagraphFormat.ListStart = 1;
        range.ParagraphFormat.ListStyle = type == MarkerType.Arabic ? MarkerStyle.Period : MarkerStyle.Undefined;
        range.ParagraphFormat.SetIndents(type == MarkerType.None ? 0 : -14, type == MarkerType.None ? 0 : 20, 0);
    }

    private void OnHeading2(object sender, RoutedEventArgs e) => ToggleHeading(Heading2Size);

    private void OnHeading3(object sender, RoutedEventArgs e) => ToggleHeading(Heading3Size);

    private void OnBold(object sender, RoutedEventArgs e) => Format(s => s.CharacterFormat.Bold = FormatEffect.Toggle);

    private void OnItalic(object sender, RoutedEventArgs e) => Format(s => s.CharacterFormat.Italic = FormatEffect.Toggle);

    private void OnUnderline(object sender, RoutedEventArgs e) => Format(s =>
        s.CharacterFormat.Underline = s.CharacterFormat.Underline == UnderlineType.Single ? UnderlineType.None : UnderlineType.Single);

    private void OnBullets(object sender, RoutedEventArgs e) => ToggleList(MarkerType.Bullet);

    private void OnNumbers(object sender, RoutedEventArgs e) => ToggleList(MarkerType.Arabic);

    private void ToggleHeading(float size) => Format(s =>
    {
        // Headings apply to whole lines, whatever part of them is selected.
        var lines = s.GetClone();
        lines.Expand(TextRangeUnit.Paragraph);
        SetSize(lines, lines.CharacterFormat.Size == size ? BodySize : size);
    });

    private void ToggleList(MarkerType type) => Format(s =>
        SetList(s, s.ParagraphFormat.ListType == type ? MarkerType.None : type));

    private void Format(Action<ITextSelection> change)
    {
        change(Editor.Document.Selection);
        ShowFormatting();
        Editor.Focus(FocusState.Programmatic);
    }

    private void OnSelectionChanged(object sender, RoutedEventArgs e) => ShowFormatting();

    /// <summary>Presses the toolbar buttons that describe the selected text.</summary>
    private void ShowFormatting()
    {
        var character = Editor.Document.Selection.CharacterFormat;
        var list = Editor.Document.Selection.ParagraphFormat.ListType;
        Heading2Button.IsChecked = character.Size == Heading2Size;
        Heading3Button.IsChecked = character.Size == Heading3Size;
        BoldButton.IsChecked = character.Bold == FormatEffect.On;
        ItalicButton.IsChecked = character.Italic == FormatEffect.On;
        UnderlineButton.IsChecked = character.Underline == UnderlineType.Single;
        BulletsButton.IsChecked = list == MarkerType.Bullet;
        NumbersButton.IsChecked = list == MarkerType.Arabic;
    }

    private void OnSideTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        // This also fires while the control is still being built.
        if (SidePanels is not null) ShowSideTab();
    }

    private void ShowSideTab()
    {
        var selected = SideTabs.Items.IndexOf(SideTabs.SelectedItem);
        for (var i = 0; i < SidePanels.Children.Count; i++)
        {
            SidePanels.Children[i].Visibility = Display.VisibleIf(i == selected);
        }
    }

    private void OnLayoutSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isWide = e.NewSize.Width >= 720;
        Layout.ColumnDefinitions[1].Width = new GridLength(isWide ? 280 : 0);
        Layout.ColumnSpacing = isWide ? 16 : 0;
        Grid.SetColumn(SideCard, isWide ? 1 : 0);
        Grid.SetRow(SideCard, isWide ? 0 : 1);
    }
}
