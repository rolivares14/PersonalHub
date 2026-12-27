using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using PersonalHub.Core.Reminders;
using PersonalHub.Data;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace PersonalHub.App;

/// <summary>
/// Shows reminders as Windows notifications. Windows itself starts the app for a moment, without a window,
/// when the next reminder is due, so this works while PersonalHub is closed.
/// </summary>
public sealed class ReminderNotifier(DataFolder folder)
{
    public const string CheckArgument = "--check-reminders";
    public const string RemoveArgument = "--remove-notifications";

    private const int TimesAhead = 10;
    private const int ShownOneByOne = 3;

    private readonly string _name = folder.IsUsual ? "PersonalHub" : "PersonalHub.Test";
    private readonly string _lastCheck = Path.Combine(folder.Path, "last-reminder-check.txt");
    private IReadOnlyList<DateTime>? _planned;

    private string IdentityKey => $@"Software\Classes\AppUserModelId\{_name}";
    private string LinkScheme => _name.ToLowerInvariant();
    private string LinkKey => $@"Software\Classes\{LinkScheme}";
    private string Arguments => folder.IsUsual ? "" : $"--data \"{folder.Path}\" ";

    /// <summary>What Windows runs when a reminder is due: shows what came due since the last check, then plans the next one.</summary>
    public void Check()
    {
        if (!File.Exists(Path.Combine(folder.Path, "personalhub.db"))) return;
        Register();

        using var store = HubStore.OpenFolder(folder.Path);
        var reminders = store.Reminders();
        var now = DateTime.Now;
        var due = ReminderPings.Between(reminders, LastCheck(now), now);
        if (due.Count > 0)
        {
            Show(due);
            // Windows takes the notification from this process, so it must not end at once.
            Thread.Sleep(TimeSpan.FromSeconds(2));
        }

        SaveCheck(now);
        Plan(reminders);
    }

    /// <summary>Tells Windows when to check next. Call it after reminders change.</summary>
    public void Plan(IReadOnlyList<Reminder> reminders)
    {
        var now = DateTime.Now;
        if (!File.Exists(_lastCheck)) SaveCheck(now);

        var times = ReminderPings.Upcoming(reminders, now, TimesAhead);
        if (_planned is not null && times.SequenceEqual(_planned)) return;

        dynamic tasks = TaskFolder();
        if (times.Count == 0) DeleteTask(tasks);
        else tasks.RegisterTask($"{_name} reminders", TaskXml(times), 6 /* create or update */, null, null, 3 /* as the signed-in user */);
        _planned = times;
    }

    /// <summary>Tells Windows the app's name and icon for notifications, and how to open it from one.</summary>
    public void Register()
    {
        using (var identity = Registry.CurrentUser.CreateSubKey(IdentityKey))
        {
            identity.SetValue("DisplayName", "PersonalHub");
            identity.SetValue("IconUri", Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        }

        using var link = Registry.CurrentUser.CreateSubKey(LinkKey);
        link.SetValue("", "URL:PersonalHub");
        link.SetValue("URL Protocol", "");
        using var command = link.CreateSubKey(@"shell\open\command");
        command.SetValue("", $"\"{Environment.ProcessPath}\" {Arguments}\"%1\"");
    }

    /// <summary>Undoes everything set up in Windows. The records stay.</summary>
    public void Remove()
    {
        DeleteTask(TaskFolder());
        Registry.CurrentUser.DeleteSubKeyTree(IdentityKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(LinkKey, throwOnMissingSubKey: false);
    }

    /// <summary>True when the user switched these notifications off in Windows.</summary>
    public bool IsTurnedOff()
    {
        try
        {
            return ToastNotificationManager.CreateToastNotifier(_name).Setting != NotificationSetting.Enabled;
        }
        catch (COMException)
        {
            // Windows only knows the setting once a notification has been shown.
            return false;
        }
    }

    public bool IsLink(string argument) => argument.StartsWith($"{LinkScheme}:", StringComparison.OrdinalIgnoreCase);

    private void Show(IReadOnlyList<Reminder> due)
    {
        var notifier = ToastNotificationManager.CreateToastNotifier(_name);
        if (due.Count > ShownOneByOne)
        {
            notifier.Show(Toast($"{due.Count} reminders are due", string.Join(", ", due.Select(r => r.Title))));
            return;
        }

        foreach (var reminder in due) notifier.Show(Toast(reminder.Title, reminder.Note));
    }

    private ToastNotification Toast(string title, string detail)
    {
        var xml = new XmlDocument();
        xml.LoadXml($"<toast activationType=\"protocol\" launch=\"{LinkScheme}:reminders\"><visual><binding template=\"ToastGeneric\"><text/><text/></binding></visual></toast>");
        var lines = xml.GetElementsByTagName("text");
        lines[0].InnerText = Clean(title);
        lines[1].InnerText = Clean(detail.Length > 0 ? detail : "Reminder");
        return new(xml);
    }

    private static string Clean(string text) => new([.. text.Take(300).Where(c => !char.IsControl(c) || c == '\n')]);

    private string TaskXml(IEnumerable<DateTime> times) => $"""
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>Shows PersonalHub reminders when they are due.</Description></RegistrationInfo>
          <Triggers>{string.Concat(times.Select(t => $"<TimeTrigger><StartBoundary>{t:yyyy-MM-ddTHH:mm:ss}</StartBoundary></TimeTrigger>"))}</Triggers>
          <Settings>
            <MultipleInstancesPolicy>Queue</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
          </Settings>
          <Actions><Exec>
            <Command>{SecurityElement.Escape(Environment.ProcessPath)}</Command>
            <Arguments>{SecurityElement.Escape(Arguments + CheckArgument)}</Arguments>
          </Exec></Actions>
        </Task>
        """;

    private static dynamic TaskFolder()
    {
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        scheduler.Connect();
        return scheduler.GetFolder("\\");
    }

    private void DeleteTask(dynamic tasks)
    {
        try
        {
            tasks.DeleteTask($"{_name} reminders", 0);
        }
        catch (FileNotFoundException)
        {
            // There was none.
        }
    }

    private DateTime LastCheck(DateTime now) =>
        File.Exists(_lastCheck)
        && DateTime.TryParse(File.ReadAllText(_lastCheck), CultureInfo.InvariantCulture, DateTimeStyles.None, out var last)
        && last < now ? last : now;

    private void SaveCheck(DateTime now) => File.WriteAllText(_lastCheck, now.ToString("s", CultureInfo.InvariantCulture));
}
