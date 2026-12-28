using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PersonalHub.Core.Vault;
using PersonalHub.Data;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;
using Windows.System;

namespace PersonalHub.App.Controls;

/// <summary>One page of an open PDF. Pages are counted from 1.</summary>
public sealed record PdfPageItem(PdfView Owner, int Number, Size Size);

/// <summary>An attached PDF, with its highlights and notes.</summary>
public sealed partial class PdfView : UserControl
{
    private const double SmallestZoom = 0.25;
    private const double LargestZoom = 4;

    private readonly MainWindow _shell;
    private readonly HubStore _store;
    private readonly HashSet<PdfPageView> _shownPages = [];
    private readonly Dictionary<int, IReadOnlyList<PdfWord>> _words = [];
    private InMemoryRandomAccessStream? _content;
    private PdfDocument? _pdf;
    private PdfWords? _reader;
    private ScrollViewer? _scroller;
    private bool _isFitting = true;
    private bool _isClosed;

    public PdfView(MainWindow shell, Attachment file)
    {
        _shell = shell;
        _store = shell.Data;
        File = file;
        InitializeComponent();
        ShowMarks();
        Loaded += OnShown;
        Unloaded += (_, _) => XamlRoot.Changed -= OnWindowChanged;
        _ = LoadAsync();
    }

    public Attachment File { get; }

    /// <summary>The size of the pages, where 1 is their real size.</summary>
    public double Zoom { get; private set; } = 1;

    public IReadOnlyList<PdfMark> Marks { get; private set; } = [];

    /// <summary>Right after a long jump the list does not know yet which page is in front, and says -1.</summary>
    private int PageNow => Math.Max(0, (PageList.ItemsPanelRoot as ItemsStackPanel)?.FirstVisibleIndex ?? 0) + 1;

    public void Close()
    {
        _isClosed = true;
        PageList.ItemsSource = null;
        _reader?.Dispose();
        _content?.Dispose();
        _content = null;
    }

    public void PageShown(PdfPageView page) => _shownPages.Add(page);

    public void PageHidden(PdfPageView page) => _shownPages.Remove(page);

    /// <summary>Draws a page this many pixels wide. Returns null if the tab was closed.</summary>
    public async Task<IRandomAccessStream?> DrawAsync(int number, double width)
    {
        if (_isClosed || _pdf is null) return null;
        try
        {
            using var page = _pdf.GetPage((uint)(number - 1));
            var picture = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(picture, new PdfPageRenderOptions { DestinationWidth = (uint)Math.Clamp(width, 1, 8000) });
            return _isClosed ? null : picture;
        }
        catch (Exception) when (_isClosed)
        {
            return null;
        }
    }

    /// <summary>The words of a page, read the first time they are needed.</summary>
    public async Task<IReadOnlyList<PdfWord>> WordsAsync(int number)
    {
        if (_words.TryGetValue(number, out var known)) return known;
        var reader = _reader;
        return _words[number] = reader is null || _isClosed ? [] : await Task.Run(() => reader.OnPage(number));
    }

    public void Highlight(int page, PdfSelection selection, bool withNote)
    {
        var mark = new PdfMark(Guid.CreateVersion7(), File.Id, page) { Boxes = selection.Boxes, Quote = selection.Text };
        if (withNote) _ = EditAsync(mark, isNew: true);
        else if (_shell.Try(() => _store.Save(mark))) ShowMarks();
    }

    public async Task EditAsync(PdfMark mark, bool isNew = false)
    {
        var isPageNote = mark.Boxes.Count == 0;
        var form = new FormDialog(_shell, isPageNote ? $"Note on page {mark.Page}" : "Highlight", canDelete: !isNew);
        var note = form.AddText("Note", mark.Note, required: isPageNote, multiline: true);
        if (await form.EditAsync(mark, () => mark with { Note = note() }, mark.Title)) ShowMarks();
    }

    private async Task LoadAsync()
    {
        try
        {
            // Everything is read into memory, so the file itself can still be removed.
            var bytes = await System.IO.File.ReadAllBytesAsync(_store.FileOf(File));
            _content = new InMemoryRandomAccessStream();
            await _content.WriteAsync(bytes.AsBuffer());
            _content.Seek(0);
            var pdf = await PdfDocument.LoadFromStreamAsync(_content);
            var sizes = await Task.Run(() => Enumerable.Range(0, (int)pdf.PageCount).Select(i =>
            {
                using var page = pdf.GetPage((uint)i);
                return page.Size;
            }).ToList());
            var reader = await Task.Run(() => TryRead(bytes));
            if (_isClosed)
            {
                reader?.Dispose();
                return;
            }

            _pdf = pdf;
            _reader = reader;
            Fit(sizes.Max(s => s.Width));
            PageList.ItemsSource = sizes.Select((size, i) => new PdfPageItem(this, i + 1, size)).ToList();
            PageCount.Text = $"of {sizes.Count}";
            PageBox.Text = "1";
            PageTools.Visibility = Visibility.Visible;
            AddNoteButton.IsEnabled = true;
            NextButton.IsEnabled = sizes.Count > 1;
            if (IsLoaded) Focus(FocusState.Programmatic); // So the keyboard scrolls the pages right away.
        }
        catch (Exception) when (!_isClosed)
        {
            // Windows reports damaged and locked PDFs in many different ways.
            Problem.Visibility = Visibility.Visible;
        }
        catch (Exception)
        {
            // The tab was closed while the file was still loading.
        }

        Busy.IsActive = false;
    }

    private static PdfWords? TryRead(byte[] bytes)
    {
        try
        {
            return new PdfWords(bytes);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null; // The pages can still be shown and highlighted by area.
        }
    }

    private void OnShown(object sender, RoutedEventArgs e)
    {
        XamlRoot.Changed += OnWindowChanged;
        SetHeight();
        if (_scroller is not null) return;
        _scroller = FindScroller(PageList);
        if (_scroller is not null) _scroller.ViewChanged += (_, _) => ShowPageNumber();
    }

    private void OnWindowChanged(XamlRoot sender, XamlRootChangedEventArgs args) => SetHeight();

    /// <summary>The pages scroll by themselves, in most of the height of the window.</summary>
    private void SetHeight() => Reader.Height = Math.Max(320, XamlRoot.Size.Height - 300);

    private static ScrollViewer? FindScroller(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScroller(child)) is { } found) return found;
        }

        return null;
    }

    private void ShowPageNumber()
    {
        if (PageBox.FocusState == FocusState.Unfocused) PageBox.Text = PageNow.ToString();
        if (_scroller is null) return;
        BackButton.IsEnabled = _scroller.VerticalOffset > 1;
        NextButton.IsEnabled = _scroller.VerticalOffset < _scroller.ScrollableHeight - 1;
    }

    private void OnPreviousPage(object sender, RoutedEventArgs e) => GoTo(PageNow - 1);

    private void OnNextPage(object sender, RoutedEventArgs e) => GoTo(PageNow + 1);

    private void ScrollTo(double offset) => _scroller?.ChangeView(null, Math.Clamp(offset, 0, _scroller.ScrollableHeight), null, disableAnimation: true);

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // The page number is a text box, and Space presses a button.
        if (_scroller is null || e.OriginalSource is TextBox || (e.Key == VirtualKey.Space && e.OriginalSource is Button)) return;
        var screen = _scroller.ViewportHeight * 0.9;
        switch (e.Key)
        {
            case VirtualKey.PageDown or VirtualKey.Space: ScrollTo(_scroller.VerticalOffset + screen); break;
            case VirtualKey.PageUp: ScrollTo(_scroller.VerticalOffset - screen); break;
            case VirtualKey.Down: ScrollTo(_scroller.VerticalOffset + 60); break;
            case VirtualKey.Up: ScrollTo(_scroller.VerticalOffset - 60); break;
            case VirtualKey.Right: GoTo(PageNow + 1); break;
            case VirtualKey.Left: GoTo(PageNow - 1); break;
            case VirtualKey.Home: ScrollTo(0); break;
            case VirtualKey.End: ScrollTo(_scroller.ScrollableHeight); break;
            default: return;
        }

        e.Handled = true;
    }

    /// <summary>The wheel moves the pages from anywhere on the tab. Over the pages themselves, the list has already done it.</summary>
    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        var wheel = e.GetCurrentPoint(this).Properties;
        if (_scroller is null || wheel.IsHorizontalMouseWheel || PageList.ItemsSource is null) return;
        ScrollTo(_scroller.VerticalOffset - wheel.MouseWheelDelta);
        e.Handled = true;
    }

    private void GoTo(int page)
    {
        if (PageList.ItemsSource is not List<PdfPageItem> pages) return;
        page = Math.Clamp(page, 1, pages.Count);
        PageList.ScrollIntoView(pages[page - 1], ScrollIntoViewAlignment.Leading);
        PageBox.Text = page.ToString();
    }

    private void OnPageKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && int.TryParse(PageBox.Text, out var page)) GoTo(page);
    }

    private void OnPageLeft(object sender, RoutedEventArgs e) => PageBox.Text = PageNow.ToString();

    private void OnZoomIn(object sender, RoutedEventArgs e) => ZoomTo(Zoom * 1.25);

    private void OnZoomOut(object sender, RoutedEventArgs e) => ZoomTo(Zoom / 1.25);

    private void ZoomTo(double zoom)
    {
        _isFitting = false;
        SetZoom(zoom);
    }

    private void OnFit(object sender, RoutedEventArgs e)
    {
        _isFitting = true;
        Fit();
    }

    private void OnPageListSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isFitting && e.NewSize.Width != e.PreviousSize.Width) Fit();
    }

    private void Fit(double? widest = null)
    {
        widest ??= (PageList.ItemsSource as List<PdfPageItem>)?.Max(p => p.Size.Width);
        if (widest > 0 && PageList.ActualWidth > 0) SetZoom((PageList.ActualWidth - 24) / widest.Value);
    }

    /// <summary>Keeps the same page in front, because every page changes height.</summary>
    private void SetZoom(double zoom)
    {
        zoom = Math.Clamp(zoom, SmallestZoom, LargestZoom);
        if (Math.Abs(zoom - Zoom) < 0.001) return;
        var page = PageNow;
        Zoom = zoom;
        foreach (var shown in _shownPages) shown.Resize();
        if (PageList.ItemsSource is null) return;
        PageList.UpdateLayout();
        GoTo(page);
    }

    private void ShowMarks()
    {
        Marks = _store.MarksOf(File);
        MarkList.ItemsSource = Marks;
        NoMarks.Visibility = Display.VisibleIf(Marks.Count == 0);
        foreach (var page in _shownPages) page.ShowMarks();
    }

    private void OnMarkClicked(object sender, ItemClickEventArgs e) => GoTo(((PdfMark)e.ClickedItem).Page);

    private async void OnEditMark(object sender, RoutedEventArgs e) => await EditAsync((PdfMark)((FrameworkElement)sender).Tag);

    private async void OnAddPageNote(object sender, RoutedEventArgs e) =>
        await EditAsync(new PdfMark(Guid.CreateVersion7(), File.Id, PageNow), isNew: true);

    private async void OnOpenElsewhere(object sender, RoutedEventArgs e) => await _shell.OpenElsewhereAsync(File);

    private void OnLayoutSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isWide = e.NewSize.Width >= 720;
        Layout.ColumnDefinitions[1].Width = new GridLength(isWide ? 280 : 0);
        Layout.ColumnSpacing = isWide ? 16 : 0;
        Grid.SetColumn(SideCard, isWide ? 1 : 0);
        Grid.SetRow(SideCard, isWide ? 0 : 1);
    }
}
