using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core.Finance;

namespace PersonalHub.App.Controls;

/// <summary>Picks a category, or splits an amount across several.</summary>
public sealed partial class CategoryEditor : StackPanel
{
    private readonly IReadOnlyList<string> _suggestions;
    private readonly Func<decimal?> _total;
    private readonly AutoSuggestBox _single;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly Button _split = new() { Content = "Split across categories" };
    private readonly TextBlock _hint = new()
    {
        Text = "Leave one amount empty to give it whatever is left.",
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["HubSecondaryTextStyle"],
    };

    public CategoryEditor(IReadOnlyList<CategoryPart> parts, IReadOnlyList<string> suggestions, Func<decimal?> total)
    {
        _suggestions = suggestions;
        _total = total;
        Spacing = 8;
        _single = Suggest(parts.Count == 1 ? parts[0].Category : "");
        _single.Header = "Category";
        _split.Click += (_, _) => AddRows();
        Children.Add(_single);
        Children.Add(_rows);
        Children.Add(_hint);
        Children.Add(_split);
        if (parts.Count > 1)
        {
            foreach (var part in parts) AddRow(part.Category, part.Amount.ToString("0.##"));
        }

        ShowRows();
    }

    private bool IsSplit => _rows.Children.Count > 0;

    /// <summary>What is wrong with the answer, or null.</summary>
    public string? Problem()
    {
        if (!IsSplit) return null;
        var rows = Rows();
        if (rows.Any(r => r.Category.Length == 0)) return "Every part needs a category.";
        if (rows.Select(r => r.Category).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() < rows.Count) return "Each category can only be used once.";
        if (rows.Any(r => r.Amount.Length > 0 && Number(r.Amount) is not > 0)) return "Every part has to be a number above 0.";
        if (rows.Count(r => r.Amount.Length == 0) > 1) return "Only one amount can be left empty.";
        if (_total() is not { } total) return null; // The amount has its own message.
        var left = total - rows.Sum(r => Number(r.Amount) ?? 0);
        var hasEmpty = rows.Any(r => r.Amount.Length == 0);
        return left < 0 ? $"The parts are {-left:C2} more than the amount."
            : hasEmpty && left == 0 ? "Nothing is left for the empty part."
            : !hasEmpty && left > 0 ? $"{left:C2} still needs a category."
            : null;
    }

    public IReadOnlyList<CategoryPart> Read()
    {
        if (!IsSplit) return [new(_single.Text.Trim(), _total() ?? 0)];
        var rows = Rows();
        var left = (_total() ?? 0) - rows.Sum(r => Number(r.Amount) ?? 0);
        return rows.Select(r => new CategoryPart(r.Category, Number(r.Amount) ?? left)).ToList();
    }

    private static decimal? Number(string text) =>
        decimal.TryParse(text, NumberStyles.Currency, CultureInfo.CurrentCulture, out var number)
            ? Math.Round(number, 2, MidpointRounding.AwayFromZero) : null;

    private List<(string Category, string Amount)> Rows() => _rows.Children.OfType<Grid>()
        .Select(row => (((AutoSuggestBox)row.Children[0]).Text.Trim(), ((TextBox)row.Children[1]).Text.Trim()))
        .ToList();

    private AutoSuggestBox Suggest(string text)
    {
        var box = new AutoSuggestBox { Text = text };
        box.TextChanged += (_, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            box.ItemsSource = _suggestions.Where(s => s.Contains(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        };
        return box;
    }

    /// <summary>The first press turns the one category into the first of two rows. Later ones add a row.</summary>
    private void AddRows()
    {
        if (!IsSplit) AddRow(_single.Text.Trim(), "");
        AddRow("", "");
        ShowRows();
    }

    private void AddRow(string category, string amount)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = Suggest(category);
        name.PlaceholderText = "Category";
        var number = new TextBox { Text = amount, PlaceholderText = "Amount" };
        var remove = new Button { Content = new FontIcon { FontSize = 12, Glyph = "\uE711" }, Height = 32, Padding = new Thickness(10, 0, 10, 0) };
        AutomationProperties.SetName(remove, "Remove part");
        remove.Click += (_, _) =>
        {
            _rows.Children.Remove(row);
            if (_rows.Children.Count == 1)
            {
                _single.Text = Rows()[0].Category;
                _rows.Children.Clear();
            }

            ShowRows();
        };
        FrameworkElement[] cells = [name, number, remove];
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }

        _rows.Children.Add(row);
    }

    private void ShowRows()
    {
        for (var i = 0; i < _rows.Children.Count; i++)
        {
            var row = (Grid)_rows.Children[i];
            AutomationProperties.SetName(row.Children[0], $"Category {i + 1}");
            AutomationProperties.SetName(row.Children[1], $"Amount {i + 1}");
        }

        _single.Visibility = Display.VisibleIf(!IsSplit);
        _hint.Visibility = Display.VisibleIf(IsSplit);
        _split.Content = IsSplit ? "Add a category" : "Split across categories";
    }
}
