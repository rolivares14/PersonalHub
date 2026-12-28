using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Media.Imaging;
using PersonalHub.Core.Settings;
using QRCoder;

namespace PersonalHub.App.Views;

public sealed partial class SettingsPage : Page, IRefreshPage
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
        ShowPhone();
    }

    /// <summary>The phone just sent something, so the code has done its work.</summary>
    public void Refresh()
    {
        PhoneCode.Visibility = Visibility.Collapsed;
        ShowPhone();
    }

    private void ShowPhone()
    {
        var phone = _shell!.Phone;
        PhonePair.Content = phone.Link is null ? "Connect your phone" : "Connect again";
        PhoneForget.Visibility = Display.VisibleIf(phone.Link is not null);
        PhoneText.Text = phone.Problem is { } problem ? $"Your phone can't reach PersonalHub: {problem}"
            : PhoneCode.Visibility == Visibility.Visible ? "In the phone app, open Settings > PC sync and scan this code. If Windows asks, allow PersonalHub on private networks. Anyone who scans the code can send fitness data here, so keep it to yourself."
            : phone.Link is null ? "Brings in steps, weight and workouts from the PersonalHub phone app over your home Wi-Fi."
            : phone.Link.LastSync is { } last ? $"Last update from your phone: {last.LocalDateTime:g}."
            : "Waiting for the first update from your phone.";
    }

    private async void OnPairPhone(object sender, RoutedEventArgs e)
    {
        TrySave(() => _shell!.Phone.Pair());
        if (_shell!.Phone is { Link: not null, Problem: null } phone)
        {
            using var maker = new QRCodeGenerator();
            using var code = maker.CreateQrCode(phone.PairingCode(), QRCodeGenerator.ECCLevel.M);
            using var picture = new MemoryStream(new PngByteQRCode(code).GetGraphic(12, drawQuietZones: true));
            var image = new BitmapImage();
            await image.SetSourceAsync(picture.AsRandomAccessStream());
            PhoneCodeImage.Source = image;
            PhoneCode.Visibility = Visibility.Visible;
        }

        ShowPhone();
    }

    private void OnForgetPhone(object sender, RoutedEventArgs e)
    {
        TrySave(_shell!.Phone.Forget);
        PhoneCode.Visibility = Visibility.Collapsed;
        ShowPhone();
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
