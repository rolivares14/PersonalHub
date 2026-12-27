using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core.Navigation;

namespace PersonalHub.App.Controls;

/// <summary>The "nothing here yet" panel for a whole page.</summary>
public sealed partial class EmptyState : UserControl
{
    public EmptyState() => InitializeComponent();

    public void Show(NavigationDestination destination)
    {
        Icon.Glyph = destination.Glyph;
        TitleText.Text = destination.EmptyTitle;
        MessageText.Text = destination.EmptyMessage;
    }
}
