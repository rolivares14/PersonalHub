using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace PersonalHub.App;

public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var folder = DataFolder.From(args);
        var notifier = new ReminderNotifier(folder);
        if (args.Contains(ReminderNotifier.CheckArgument)) return Quietly(folder, notifier.Check);
        if (args.Contains(ReminderNotifier.RemoveArgument)) return Quietly(folder, notifier.Remove);

        WinRT.ComWrappersSupport.InitializeComWrappers();

        // A second copy hands over to the one already open, such as when a notification is clicked.
        var main = AppInstance.FindOrRegisterForKey(folder.Path.ToUpperInvariant().Replace('\\', '/'));
        if (!main.IsCurrent)
        {
            AllowSetForegroundWindow(main.ProcessId);
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            Task.Run(() => main.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }

        Application.Start(start =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App(folder, notifier, firstPage: args.Select(notifier.PageOf).FirstOrDefault(p => p is not null));
        });
        return 0;
    }

    /// <summary>Nobody is watching these runs, so a problem goes into a file next to the records.</summary>
    private static int Quietly(DataFolder folder, Action work)
    {
        try
        {
            work();
            return 0;
        }
        catch (Exception ex)
        {
            if (Directory.Exists(folder.Path)) File.WriteAllText(Path.Combine(folder.Path, "reminder-error.txt"), $"{DateTime.Now:s} {ex}");
            return 1;
        }
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
