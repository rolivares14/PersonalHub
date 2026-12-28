using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Reminders;

namespace PersonalHub.App.Views;

public sealed partial class RemindersPage : Page, IRecordPage
{
    private MainWindow _shell = null!;

    public RemindersPage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        NothingYet.Show(NavigationCatalog.Find(NavigationCatalog.RemindersKey)!);
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Reload();
    }

    public async void Open(IRecord record)
    {
        if (record is Reminder reminder) await Edit(reminder, isNew: false);
    }

    private void Reload()
    {
        NotificationBar.IsOpen = _shell.NotificationProblem is not null || _shell.AreNotificationsOff;
        NotificationBar.Title = _shell.NotificationProblem is null ? "Notifications are off for PersonalHub" : "Reminders won't show as notifications";
        NotificationBar.Message = _shell.NotificationProblem ?? "Turn them on in Windows Settings, under System > Notifications.";
        var groups = ReminderGroup.From(_shell.Data.Reminders(), Today);
        NothingYet.Visibility = Display.VisibleIf(groups.Count == 0);
        ListCard.Visibility = Display.VisibleIf(groups.Count > 0);
        GroupSource.Source = groups;
        ReminderList.ItemsSource = GroupSource.View;
    }

    private async Task Edit(Reminder reminder, bool isNew)
    {
        var form = new FormDialog(_shell, isNew ? "New reminder" : "Edit reminder", canDelete: !isNew);
        var title = form.AddText("Title", reminder.Title, required: true);
        var date = form.AddDate("Date", reminder.Date, required: true);
        var time = form.AddTime("Time", reminder.Time);
        var repeat = form.AddChoice("Repeats", Enum.GetNames<ReminderRepeat>(), (int)reminder.Repeat);
        var note = form.AddText("Note", reminder.Note);
        var changed = await form.EditAsync(reminder, () => reminder with
        {
            Title = title(),
            Date = date()!.Value,
            Day = date() == reminder.Date ? reminder.Day : date()!.Value.Day,
            Time = time(),
            Repeat = (ReminderRepeat)repeat(),
            Note = note(),
        }, reminder.Title);
        if (changed) Reload();
    }

    private async void OnNewReminder(object sender, RoutedEventArgs e) => await Edit(new(Guid.CreateVersion7(), "", Today), isNew: true);

    private async void OnReminderClicked(object sender, ItemClickEventArgs e) => await Edit((Reminder)e.ClickedItem, isNew: false);

    private void OnTicked(object sender, RoutedEventArgs e)
    {
        var reminder = (Reminder)((CheckBox)sender).Tag;
        _shell.Try(() => _shell.Data.Save(reminder.IsDone ? reminder with { IsDone = false } : reminder.Finish(Today)));
        Reload();
    }

    private void OnSampleChanged(object? sender, EventArgs e) => Reload();
}
