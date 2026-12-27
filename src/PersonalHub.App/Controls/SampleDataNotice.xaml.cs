using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PersonalHub.App.Controls;

/// <summary>Says when sample data is on screen and lets the user switch it off.</summary>
public sealed partial class SampleDataNotice : UserControl
{
    private MainWindow? _shell;

    public SampleDataNotice() => InitializeComponent();

    /// <summary>Raised after the choice changes, so the page can show the right content.</summary>
    public event EventHandler? Changed;

    public bool IsShowingSample => _shell?.Settings.ShowSampleData == true;

    public void Attach(MainWindow shell)
    {
        _shell = shell;
        SampleBar.IsOpen = IsShowingSample;
    }

    private void OnTurnOff(object sender, RoutedEventArgs e)
    {
        try
        {
            _shell?.SetSampleData(false);
            SaveError.IsOpen = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveError.Message = ex.Message;
            SaveError.IsOpen = true;
        }

        SampleBar.IsOpen = IsShowingSample;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
