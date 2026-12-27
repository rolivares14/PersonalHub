using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core;
using PersonalHub.Core.Finance;

namespace PersonalHub.App.Controls;

/// <summary>A pop-up form. Each Add method puts a field on it and returns something to read the answer from.</summary>
public sealed partial class FormDialog : ContentDialog
{
    private readonly MainWindow _shell;
    private readonly StackPanel _fields = new() { Spacing = 12, Margin = new Thickness(0, 0, 16, 0) };
    private readonly InfoBar _problem = new() { Severity = InfoBarSeverity.Error, IsClosable = false };
    private readonly List<Func<string?>> _checks = [];

    public FormDialog(MainWindow shell, string title, bool canDelete = false)
    {
        _shell = shell;
        shell.Prepare(this);
        Title = title;
        PrimaryButtonText = "Save";
        SecondaryButtonText = canDelete ? "Delete" : "";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        var layout = new StackPanel { Width = 400, Spacing = 12 };
        layout.Children.Add(new ScrollViewer { Content = _fields, MaxHeight = 440 });
        layout.Children.Add(_problem);
        Content = layout;
        PrimaryButtonClick += OnSave;
    }

    public Func<string> AddText(string label, string value, bool required = false, bool multiline = false)
    {
        var box = new TextBox { Header = label };
        if (multiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.MinHeight = 200;
        }

        // A box for single lines drops everything after the first one, so this comes last.
        box.Text = value;

        _fields.Children.Add(box);
        if (required) CheckField(box, () => box.Text.Trim().Length == 0 ? $"{label} is needed." : null);

        // Text boxes separate lines with a carriage return alone.
        return () => box.Text.Trim().ReplaceLineEndings("\n");
    }

    public Func<string> AddSuggestions(string label, string value, IReadOnlyList<string> suggestions, bool required = false)
    {
        var box = new AutoSuggestBox { Header = label, Text = value };
        box.TextChanged += (_, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            box.ItemsSource = suggestions.Where(s => s.Contains(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        };
        _fields.Children.Add(box);
        if (required) CheckField(box, () => box.Text.Trim().Length == 0 ? $"{label} is needed." : null);
        return () => box.Text.Trim();
    }

    /// <summary>A number of 0 or more, rounded to the given decimals. Blank reads as null.</summary>
    public Func<decimal?> AddNumber(string label, decimal? value, bool required = true, int decimals = 2, bool allowZero = false, bool allowNegative = false)
    {
        var box = new TextBox { Header = label, Text = value?.ToString("0." + new string('#', decimals)) ?? "" };
        decimal? Read() => decimal.TryParse(box.Text, NumberStyles.Currency, CultureInfo.CurrentCulture, out var number)
            ? Math.Round(number, decimals, MidpointRounding.AwayFromZero)
            : null;
        _fields.Children.Add(box);
        CheckField(box, () =>
        {
            if (box.Text.Trim().Length == 0) return required ? $"{label} is needed." : null;
            return Read() is not { } number ? $"{label} has to be a number."
                : number < 0 && !allowNegative ? $"{label} cannot be negative."
                : number == 0 && !allowZero ? $"{label} has to be more than 0."
                : Math.Abs(number) > 1_000_000_000_000 ? $"{label} is too large."
                : null;
        });
        return Read;
    }

    public Func<DateOnly?> AddDate(string label, DateOnly? value, bool required = false)
    {
        var picker = new CalendarDatePicker { Header = label, Date = value?.ToDateTime(TimeOnly.MinValue), PlaceholderText = "No date" };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(picker);
        if (required)
        {
            CheckField(row, () => picker.Date is null ? $"{label} is needed." : null);
        }
        else
        {
            var clear = new Button { Content = "Clear", VerticalAlignment = VerticalAlignment.Bottom };
            AutomationProperties.SetName(clear, $"Clear {label.ToLower(CultureInfo.CurrentCulture)}");
            clear.Click += (_, _) => picker.Date = null;
            row.Children.Add(clear);
        }

        _fields.Children.Add(row);
        return () => picker.Date is { } date ? DateOnly.FromDateTime(date.LocalDateTime) : null;
    }

    public Func<TimeOnly?> AddTime(string label, TimeOnly? value)
    {
        var picker = new TimePicker { Header = label, SelectedTime = value?.ToTimeSpan() };
        var clear = new Button { Content = "Clear", VerticalAlignment = VerticalAlignment.Bottom };
        AutomationProperties.SetName(clear, $"Clear {label.ToLower(CultureInfo.CurrentCulture)}");
        clear.Click += (_, _) => picker.SelectedTime = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(picker);
        row.Children.Add(clear);
        _fields.Children.Add(row);
        return () => picker.SelectedTime is { } time ? TimeOnly.FromTimeSpan(time) : null;
    }

    /// <summary>Returns the position of the chosen option.</summary>
    public Func<int> AddChoice(string label, IEnumerable<string> options, int selected, Action<int>? changed = null)
    {
        var box = new ComboBox { Header = label, ItemsSource = options.ToList(), SelectedIndex = selected, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (changed is not null) box.SelectionChanged += (_, _) => changed(box.SelectedIndex);
        _fields.Children.Add(box);
        CheckField(box, () => box.SelectedIndex < 0 ? $"{label} is needed." : null);
        return () => box.SelectedIndex;
    }

    /// <summary>Returns the positions of the ticked options.</summary>
    public Func<IReadOnlyList<int>> AddChecks(string label, IReadOnlyList<(string Text, bool IsChecked)> options)
    {
        if (options.Count == 0) return () => [];
        var boxes = options.Select(o => new CheckBox { Content = o.Text, IsChecked = o.IsChecked }).ToList();
        var list = new StackPanel();
        list.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) });
        boxes.ForEach(list.Children.Add);
        _fields.Children.Add(list);
        return () => Enumerable.Range(0, boxes.Count).Where(i => boxes[i].IsChecked == true).ToList();
    }

    public Func<string> AddFolder(string label, string value)
    {
        var box = new TextBox { Header = label, Text = value, PlaceholderText = "None" };
        var browse = new Button { Content = "Browse", VerticalAlignment = VerticalAlignment.Bottom };
        browse.Click += async (_, _) => box.Text = await _shell.PickFolderAsync() ?? box.Text;
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(browse, 1);
        row.Children.Add(box);
        row.Children.Add(browse);
        _fields.Children.Add(row);
        return () => box.Text.Trim().Trim('"');
    }

    public void AddNote(string text) => _fields.Children.Add(new TextBlock
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["HubSecondaryTextStyle"],
    });

    public Func<bool> AddCheckBox(string text, bool isChecked)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = isChecked };
        AutomationProperties.SetName(box, text);
        _fields.Children.Add(box);
        return () => box.Visibility == Visibility.Visible && box.IsChecked == true;
    }

    /// <summary>One category, or several with an amount each. Total reads the amount they have to add up to.</summary>
    public Func<IReadOnlyList<CategoryPart>> AddCategories(IReadOnlyList<CategoryPart> parts, IReadOnlyList<string> suggestions, Func<decimal?> total)
    {
        var editor = new CategoryEditor(parts, suggestions, total);
        _fields.Children.Add(editor);
        CheckField(editor, editor.Problem);
        return editor.Read;
    }

    /// <summary>Hides or shows the field added last. Returns a switch for it.</summary>
    public Action<bool> LastField()
    {
        var field = _fields.Children[^1];
        return show => field.Visibility = Display.VisibleIf(show);
    }

    /// <summary>Adds a rule that is tried on saving. It returns what is wrong, or null.</summary>
    public void AddCheck(Func<string?> check) => _checks.Add(check);

    /// <summary>Shows the form, then saves or deletes the record. Returns whether anything changed.</summary>
    public Task<bool> EditAsync(IRecord record, Func<IRecord> edited, string name, string deleteNote = "This cannot be undone.") =>
        EditAsync(record, () => _shell.Data.Save(edited()), name, deleteNote);

    /// <summary>The same, for a record that is saved in its own way.</summary>
    public async Task<bool> EditAsync(IRecord record, Action save, string name, string deleteNote = "This cannot be undone.")
    {
        switch (await ShowAsync())
        {
            case ContentDialogResult.Primary:
                return _shell.Try(save);
            case ContentDialogResult.Secondary:
                return await _shell.ConfirmAsync($"Delete \"{name}\"?", deleteNote) && _shell.Try(() => _shell.Data.Delete(record));
            default:
                return false;
        }
    }

    /// <summary>A field that is hidden for the current choices is not checked.</summary>
    private void CheckField(UIElement field, Func<string?> check) =>
        _checks.Add(() => field.Visibility == Visibility.Visible ? check() : null);

    private void OnSave(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var problem = _checks.Select(check => check()).FirstOrDefault(p => p is not null);
        _problem.Message = problem ?? "";
        _problem.IsOpen = problem is not null;
        args.Cancel = problem is not null;
    }
}
