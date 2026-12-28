using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PersonalHub.App.Controls;

/// <summary>Moves a page's buttons below its title when they no longer fit beside it.</summary>
internal static class HeaderFlow
{
    private const double NarrowWidth = 640;

    /// <summary>The header has the title first and the buttons second.</summary>
    public static void Attach(Grid header)
    {
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var (title, buttons) = ((FrameworkElement)header.Children[0], (FrameworkElement)header.Children[1]);
        header.SizeChanged += (_, e) =>
        {
            var isNarrow = e.NewSize.Width < NarrowWidth;
            Grid.SetColumnSpan(title, isNarrow ? 2 : 1);
            Grid.SetRow(buttons, isNarrow ? 1 : 0);
            Grid.SetColumn(buttons, isNarrow ? 0 : 1);
            Grid.SetColumnSpan(buttons, isNarrow ? 2 : 1);
            buttons.HorizontalAlignment = isNarrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        };
    }
}
