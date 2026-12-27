using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core.Calendar;
using Windows.System;

namespace PersonalHub.App.Views;

public sealed partial class CalendarPage : Page, IPlacePage
{
    private const int DaysInWeek = 7;
    private const double NarrowDay = 88;

    private static readonly DateTimeFormatInfo Format = CultureInfo.CurrentCulture.DateTimeFormat;

    private MainWindow _shell = null!;
    private DateOnly _month;

    public CalendarPage()
    {
        InitializeComponent();
        _ = new CardFlow(Cards, wide: [9, 3], medium: [12, 12], narrow: [12, 12]);
        for (var i = 0; i < DaysInWeek; i++)
        {
            WeekdayRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var name = new TextBlock
            {
                Text = Format.AbbreviatedDayNames[((int)Format.FirstDayOfWeek + i) % DaysInWeek],
                Style = (Style)Application.Current.Resources["HubSecondaryTextStyle"],
                TextAlignment = TextAlignment.Center,
            };
            Grid.SetColumn(name, i);
            WeekdayRow.Children.Add(name);
        }
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Show(_shell.LastDay ?? Today);
    }

    public object Place => (DayGrid.SelectedItem as CalendarDay)?.Date ?? Today;

    public void GoTo(object place) => Show((DateOnly)place);

    /// <summary>Shows the month the day is in, with that day chosen.</summary>
    private void Show(DateOnly day)
    {
        var calendar = new CalendarMonth(day, Today, Format.FirstDayOfWeek, _shell.Data.Projects(), _shell.Data.Finance(), _shell.Data.Reminders());
        _month = calendar.Month;
        MonthText.Text = Display.Month(_month);
        DayGrid.ItemsSource = calendar.Days;
        DayGrid.SelectedItem = calendar.Days.First(d => d.Date == day);
    }

    private void ShowMonth(DateOnly month) => Show(month.Year == Today.Year && month.Month == Today.Month ? Today : month);

    private void OnToday(object sender, RoutedEventArgs e) => Show(Today);

    private void OnPrevious(object sender, RoutedEventArgs e) => ShowMonth(_month.AddMonths(-1));

    private void OnNext(object sender, RoutedEventArgs e) => ShowMonth(_month.AddMonths(1));

    private void OnSampleChanged(object? sender, EventArgs e) => Show(_shell.LastDay ?? Today);

    private void OnDayChosen(object sender, SelectionChangedEventArgs e)
    {
        if (DayGrid.SelectedItem is not CalendarDay day) return;

        // Remembered so that going back from an item shows the same day.
        _shell.LastDay = day.IsToday ? null : day.Date;
        DayCard.Title = Display.LongDay(day.Date);
        DayCard.IsEmpty = day.Items.Count == 0;
        ItemList.ItemsSource = day.Items;
        _shell.NotePlace();
    }

    /// <summary>The list on its own would treat the month as one long column.</summary>
    private void OnDayKey(object sender, KeyRoutedEventArgs e)
    {
        var step = e.Key switch
        {
            VirtualKey.Left => -1,
            VirtualKey.Right => 1,
            VirtualKey.Up => -DaysInWeek,
            VirtualKey.Down => DaysInWeek,
            _ => 0,
        };
        if (step == 0) return;

        e.Handled = true;
        var index = DayGrid.SelectedIndex + step;
        if (index < 0 || index >= DayGrid.Items.Count) return;
        DayGrid.SelectedIndex = index;
        (DayGrid.ContainerFromIndex(index) as Control)?.Focus(FocusState.Keyboard);
    }

    private void OnGridResized(object sender, SizeChangedEventArgs e)
    {
        var template = e.NewSize.Width / DaysInWeek < NarrowDay ? "NarrowDayTemplate" : "WideDayTemplate";
        DayGrid.ItemTemplate = (DataTemplate)Resources[template];
    }

    private void OnItemClicked(object sender, ItemClickEventArgs e) => _shell.Open(((CalendarItem)e.ClickedItem).Record);
}
