using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using PersonalHub.Core.Vault;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.UI;

namespace PersonalHub.App.Controls;

/// <summary>Draws one page with its highlights, and lets the mouse select words on it. The list reuses these while scrolling.</summary>
public sealed partial class PdfPageView : Grid
{
    // A PDF page is paper: it stays white in dark mode, so these do not follow the theme.
    private static readonly Color MarkColor = Color.FromArgb(0x66, 0xFF, 0xC4, 0x00);
    private static readonly Color SelectionColor = Color.FromArgb(0x55, 0x00, 0x78, 0xD4);

    private readonly Image _picture = new() { Stretch = Stretch.Fill };
    private readonly Canvas _marks = new();
    private readonly Canvas _selection = new();
    private PdfPageItem? _page;
    private Point? _start;
    private PdfSelection? _selected;
    private int _drawing;

    public PdfPageView()
    {
        Background = new SolidColorBrush(Colors.White);
        Children.Add(_picture);
        Children.Add(_marks);
        Children.Add(_selection);
        Loaded += (_, _) => _page?.Owner.PageShown(this);
        Unloaded += (_, _) => _page?.Owner.PageHidden(this);
        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCaptureLost += (_, _) => _start = null;
    }

    public PdfPageItem? Page
    {
        get => _page;
        set
        {
            if (value is null || value == _page) return;
            _page = value;
            value.Owner.PageShown(this);
            _picture.Source = null;
            AutomationProperties.SetName(this, $"Page {value.Number}");
            Resize();
        }
    }

    public void Resize()
    {
        if (_page is null) return;
        Width = _page.Size.Width * _page.Owner.Zoom;
        Height = _page.Size.Height * _page.Owner.Zoom;
        ClearSelection();
        ShowMarks();
        _ = DrawAsync(_page);
    }

    public void ShowMarks()
    {
        _marks.Children.Clear();
        if (_page is null) return;
        foreach (var mark in _page.Owner.Marks.Where(m => m.Page == _page.Number)) AddBoxes(_marks, mark.Boxes, MarkColor, mark.Note);
    }

    private async Task DrawAsync(PdfPageItem page)
    {
        var drawing = ++_drawing;

        // While scrolling or resizing quickly, only the last request is worth drawing.
        await Task.Delay(40);
        if (drawing != _drawing) return;
        using var picture = await page.Owner.DrawAsync(page.Number, Width * (XamlRoot?.RasterizationScale ?? 1));
        if (picture is null || drawing != _drawing) return;
        var image = new BitmapImage();
        await image.SetSourceAsync(picture);
        if (drawing == _drawing) _picture.Source = image;
    }

    private void AddBoxes(Canvas canvas, IEnumerable<PdfBox> boxes, Color color, string note = "")
    {
        foreach (var box in boxes)
        {
            var area = new Rectangle { Width = box.Width * Width, Height = box.Height * Height, Fill = new SolidColorBrush(color), RadiusX = 2, RadiusY = 2 };
            Canvas.SetLeft(area, box.X * Width);
            Canvas.SetTop(area, box.Y * Height);
            if (note.Length > 0) ToolTipService.SetToolTip(area, note);
            canvas.Children.Add(area);
        }
    }

    private void ClearSelection()
    {
        _selected = null;
        _selection.Children.Clear();
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        // Touch keeps scrolling the pages.
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _page is null) return;
        ClearSelection();
        _start = e.GetCurrentPoint(this).Position;
        CapturePointer(e.Pointer);
        _page.Owner.Focus(FocusState.Pointer);
        e.Handled = true;
        _ = _page.Owner.WordsAsync(_page.Number);
    }

    private async void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_start is not { } start || _page is not { } page) return;
        var at = e.GetCurrentPoint(this).Position;
        if (Math.Abs(at.X - start.X) + Math.Abs(at.Y - start.Y) < 6) return;
        var words = await page.Owner.WordsAsync(page.Number);
        if (_start != start || _page != page) return;
        ClearSelection();
        _selected = PdfSelection.Between(words, Across(start.X), Down(start.Y), Across(at.X), Down(at.Y));
        AddBoxes(_selection, _selected.Boxes, SelectionColor);
    }

    private async void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_start is null || _page is not { } page) return;
        _start = null;
        ReleasePointerCapture(e.Pointer);
        var at = e.GetCurrentPoint(this).Position;
        if (_selected is { } selected)
        {
            Offer(page, selected, at);
        }
        else if (page.Owner.Marks.LastOrDefault(m => m.Page == page.Number && m.Boxes.Any(b => b.Contains(Across(at.X), Down(at.Y)))) is { } mark)
        {
            await page.Owner.EditAsync(mark);
        }
    }

    /// <summary>Asks what to do with the selected words.</summary>
    private void Offer(PdfPageItem page, PdfSelection selected, Point at)
    {
        var menu = new MenuFlyout();
        void Add(string text, Action action)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        Add("Highlight", () => page.Owner.Highlight(page.Number, selected, withNote: false));
        Add("Highlight with a note", () => page.Owner.Highlight(page.Number, selected, withNote: true));
        if (selected.Text.Length > 0)
        {
            Add("Copy", () =>
            {
                var copy = new DataPackage();
                copy.SetText(selected.Text);
                Clipboard.SetContent(copy);
            });
        }

        menu.Closed += (_, _) => ClearSelection();
        menu.ShowAt(this, at);
    }

    private double Across(double x) => Math.Clamp(x / Width, 0, 1);

    private double Down(double y) => Math.Clamp(y / Height, 0, 1);
}
