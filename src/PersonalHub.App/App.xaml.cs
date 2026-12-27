using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Settings;
using PersonalHub.Data;
using Windows.ApplicationModel.Activation;

namespace PersonalHub.App;

public partial class App : Application
{
    private readonly DataFolder _folder;
    private readonly ReminderNotifier _notifier;
    private readonly bool _opensReminders;
    private Window? _window;

    public App(DataFolder folder, ReminderNotifier notifier, bool opensReminders)
    {
        _folder = folder;
        _notifier = notifier;
        _opensReminders = opensReminders;
        InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var folder = _folder.Path;
        try
        {
            var main = new MainWindow(new JsonSettingsStore(Path.Combine(folder, "settings.json")), HubStore.OpenFolder(folder), _notifier);
            if (_opensReminders) main.Navigate(NavigationCatalog.RemindersKey);
            _window = main;
        }
        catch (Exception ex) when (MainWindow.IsStorageProblem(ex))
        {
            _window = CannotOpen(folder, ex);
        }

        var queue = DispatcherQueue.GetForCurrentThread();
        AppInstance.GetCurrent().Activated += (_, e) => queue.TryEnqueue(() => ComeForward(e));
        _window.Activate();
    }

    /// <summary>The app was started again while it was open, or a notification was clicked.</summary>
    private void ComeForward(AppActivationArguments e)
    {
        if (_window is null) return;
        if (_window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        _window.Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(_window));
        var isLink = e.Data switch
        {
            IProtocolActivatedEventArgs protocol => _notifier.IsLink(protocol.Uri.OriginalString),
            ILaunchActivatedEventArgs launch => launch.Arguments.Split('"', ' ').Any(_notifier.IsLink),
            _ => false,
        };
        if (isLink && _window is MainWindow main) main.ShowReminders();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    private static Window CannotOpen(string folder, Exception ex) => new()
    {
        Title = "PersonalHub",
        Content = new TextBlock
        {
            Text = $"PersonalHub could not open your records in {folder}. Nothing in that folder was deleted.\n\n{ex.Message}",
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Margin = new Thickness(32),
        },
    };
}
