using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core.Fitness;

namespace PersonalHub.App.Views;

/// <summary>One day in the row under the workout gauge.</summary>
public sealed record WorkoutDay(DateOnly Date, WorkoutKind? Workout)
{
    public bool IsDone => Workout is not null;

    public string Kind => Workout?.ToString() ?? "";

    public override string ToString() => $"{Display.LongDay(Date)}: {(Workout is { } kind ? FitnessSnapshot.KindName(kind) : "no workout")}";
}

public sealed partial class FitnessPage : Page, IRefreshPage
{
    private MainWindow _shell = null!;
    private FitnessSnapshot _data = new();

    public FitnessPage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        _ = new CardFlow(Cards, wide: [4, 5, 3, 12], medium: [5, 7, 12, 12], narrow: [12, 12, 12, 12]);
        MeasureChoice.ItemsSource = Enum.GetNames<FitnessMeasure>();
        SpanChoice.ItemsSource = Enum.GetNames<HistorySpan>().Select(s => $"By {s.ToLowerInvariant()}").ToList();
        MeasureChoice.SelectedIndex = SpanChoice.SelectedIndex = 0;
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static DayOfWeek FirstDay => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Reload();
    }

    public void Refresh() => Reload();

    private void Reload()
    {
        _data = _shell.Data.Fitness();
        var (plan, today) = (_data.Plan, _data.On(Today));

        var hasReminders = plan.LogReminder is not null || plan.WorkoutReminder is not null;
        NotificationBar.IsOpen = hasReminders && (_shell.NotificationProblem is not null || _shell.AreNotificationsOff);
        NotificationBar.Title = _shell.NotificationProblem is null ? "Notifications are off for PersonalHub" : "Reminders won't show as notifications";
        NotificationBar.Message = _shell.NotificationProblem ?? "Turn them on in Windows Settings, under System > Notifications.";

        StepsRing.Value = _data.StepPercent(Today);
        AutomationProperties.SetName(StepsRing, $"{StepsRing.Value:0}% of today's step goal");
        StepsText.Text = _data.StepsOn(Today).ToString("N0");
        StepsGoal.Text = $"of {plan.StepGoal:N0}";
        StepsLeft.Text = today?.Steps is not { } steps ? "Not logged yet"
            : steps >= plan.StepGoal ? "Goal reached"
            : $"{plan.StepGoal - steps:N0} to go";

        var done = _data.WorkoutsInWeekOf(Today, FirstDay);
        WorkoutsRing.Value = 100.0 * done / plan.WorkoutsPerWeek;
        AutomationProperties.SetName(WorkoutsRing, $"{done} of {plan.WorkoutsPerWeek} workouts this week");
        WorkoutsText.Text = done.ToString();
        WorkoutsGoal.Text = $"of {plan.WorkoutsPerWeek}";
        var week = FitnessSnapshot.StartOf(Today, HistorySpan.Week, FirstDay);
        WeekDays.ItemsSource = Enumerable.Range(0, 7).Select(week.AddDays).Select(d => new WorkoutDay(d, _data.On(d)?.Workout)).ToList();
        WeightsBox.IsChecked = today?.HasWeights == true;
        CardioBox.IsChecked = today?.HasCardio == true;

        WeightCard.IsEmpty = _data.LatestWeight is null;
        if (_data.LatestWeight is { } weight)
        {
            var percent = _data.WeightPercent;
            WeightRing.Value = percent ?? 0;
            AutomationProperties.SetName(WeightRing, percent is null ? "No goal weight set" : $"{percent:0}% of the way to your goal weight");
            WeightText.Text = Weights.Text(weight, plan.Unit);
            WeightPercent.Text = percent is null ? "" : $"{percent:0}% there";
            WeightDetail.Text = plan.GoalWeight is { } goal
                ? $"From {Weights.Text(_data.FirstWeight!.Value, plan.Unit)} to {Weights.Text(goal, plan.Unit)}"
                : "Set a goal weight to see your progress.";
        }

        ShowHistory();
    }

    private void ShowHistory()
    {
        if (MeasureChoice.SelectedIndex < 0 || SpanChoice.SelectedIndex < 0) return;
        var (measure, span) = ((FitnessMeasure)MeasureChoice.SelectedIndex, (HistorySpan)SpanChoice.SelectedIndex);
        var points = _data.History(measure, span, Today, FirstDay);
        double? target = measure switch
        {
            FitnessMeasure.Steps => _data.Plan.StepGoal,
            FitnessMeasure.Weight => _data.Plan.GoalWeight is { } goal ? (double)Weights.FromKilograms(goal, _data.Plan.Unit) : null,
            _ => span == HistorySpan.Week ? _data.Plan.WorkoutsPerWeek : null,
        };
        var what = measure switch
        {
            FitnessMeasure.Steps => span == HistorySpan.Day ? "Steps" : "Average steps a day",
            FitnessMeasure.Weight => $"{(span == HistorySpan.Day ? "Weight" : "Average weight")} in {(_data.Plan.Unit == WeightUnit.Pounds ? "pounds" : "kilograms")}",
            _ => "Workouts",
        };
        HistoryNote.Text = points.Count == 0
            ? "Your history will start with the first day you log."
            : $"{what} since {Display.LongDate(_data.FirstTracked(measure))}.{(target is null ? "" : " The dashed line is your target.")}{(span == HistorySpan.Day ? " Click a day to change it." : "")}";
        Chart.Visibility = Display.VisibleIf(points.Count > 0);
        Chart.Show(points, span, target, measure == FitnessMeasure.Weight, $"{what} by {span.ToString().ToLowerInvariant()}");
    }

    private void OnHistoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_shell is not null) ShowHistory();
    }

    private async void OnHistoryPicked(object? sender, HistoryPoint point)
    {
        if (SpanChoice.SelectedIndex == (int)HistorySpan.Day && await FitnessForms.EditDayAsync(_shell, point.From)) Reload();
    }

    private void OnWorkoutTicked(object sender, RoutedEventArgs e)
    {
        var day = _shell.Data.Fitness().On(Today) ?? new(Guid.CreateVersion7(), Today);
        _shell.Try(() => FitnessForms.Save(_shell, day with { Workout = FitnessDay.KindOf(WeightsBox.IsChecked == true, CardioBox.IsChecked == true) }));
        Reload();
    }

    private async void OnLogToday(object sender, RoutedEventArgs e)
    {
        if (await FitnessForms.EditDayAsync(_shell, Today)) Reload();
    }

    private async void OnLogAnotherDay(object sender, RoutedEventArgs e)
    {
        if (await FitnessForms.LogAnotherDayAsync(_shell, Today)) Reload();
    }

    private async void OnEditPlan(object sender, RoutedEventArgs e)
    {
        if (await FitnessForms.EditPlanAsync(_shell)) Reload();
    }

    private void OnSampleChanged(object? sender, EventArgs e) => Reload();
}
