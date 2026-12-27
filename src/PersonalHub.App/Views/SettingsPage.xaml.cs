using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.Core.Settings;

namespace PersonalHub.App.Views;

public sealed partial class SettingsPage : Page
{
    private MainWindow? _shell;

    public SettingsPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var shell = (MainWindow)e.Parameter;

        // The choices are listed in the same order as AppThemePreference.
        ThemeChoice.SelectedIndex = (int)shell.Settings.Theme;
        SampleSwitch.IsOn = shell.Settings.ShowSampleData;
        _shell = shell;
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_shell is null || ThemeChoice.SelectedIndex < 0)
        {
            return;
        }

        TrySave(() => _shell.SetTheme((AppThemePreference)ThemeChoice.SelectedIndex));
    }

    private void OnSampleToggled(object sender, RoutedEventArgs e)
    {
        if (_shell is not null)
        {
            TrySave(() => _shell.SetSampleData(SampleSwitch.IsOn));
        }
    }

    private void TrySave(Action save)
    {
        try
        {
            save();
            SaveError.IsOpen = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveError.Message = ex.Message;
            SaveError.IsOpen = true;
        }
    }
}
