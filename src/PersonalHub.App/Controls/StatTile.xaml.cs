using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace PersonalHub.App.Controls;

/// <summary>One headline number that opens its page when clicked.</summary>
public sealed partial class StatTile : UserControl
{
    private string _value = "";

    public StatTile() => InitializeComponent();

    public event EventHandler? Opened;

    public string Label { get; set; } = "";

    /// <summary>A Segoe Fluent Icons character.</summary>
    public string Glyph { get; set; } = "";

    /// <summary>The page this tile opens.</summary>
    public string Target { get; set; } = "";

    public string Value
    {
        get => _value;
        set
        {
            _value = value;
            ValueText.Text = value;
            AutomationProperties.SetName(TileButton, $"{Label}: {value}");
        }
    }

    private void OnClick(object sender, RoutedEventArgs e) => Opened?.Invoke(this, EventArgs.Empty);
}
