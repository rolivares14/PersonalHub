using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using PersonalHub.Core.Settings;
using PersonalHub.Data;
using Windows.ApplicationModel.Activation;

namespace PersonalHub.App;

public partial class App : Application
{
    private readonly DataFolder _folder;
    private readonly ReminderNotifier _notifier;
    private readonly string? _firstPage;
    private Window? _window;

    public App(DataFolder folder, ReminderNotifier notifier, string? firstPage)
    {
        _folder = folder;
        _notifier = notifier;
        _firstPage = firstPage;
        InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var folder = _folder.Path;
        try
        {
            var records = HubStore.OpenFolder(folder);
            var main = new MainWindow(new JsonSettingsStore(Path.Combine(folder, "settings.json")), records, _notifier, new PhoneListener(folder, records));
            if (_firstPage is not null) main.Navigate(_firstPage);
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
        var page = e.Data switch
        {
            IProtocolActivatedEventArgs protocol => _notifier.PageOf(protocol.Uri.OriginalString),
            ILaunchActivatedEventArgs launch => launch.Arguments.Split('"', ' ').Select(_notifier.PageOf).FirstOrDefault(p => p is not null),
            _ => null,
        };
        if (page is not null && _window is MainWindow main) main.ShowFromNotification(page);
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
