using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace PersonalHub.App.Controls;

/// <summary>Finds a Themes/Colors.xaml brush for shapes created in code, which cannot use ThemeResource.</summary>
internal static class ThemeBrush
{
    private static readonly AccessibilitySettings Accessibility = new();

    public static Brush Get(FrameworkElement element, string key)
    {
        var theme = Accessibility.HighContrast ? "HighContrast"
            : element.ActualTheme == ElementTheme.Light ? "Light"
            : "Default";
        foreach (var dictionary in Application.Current.Resources.MergedDictionaries)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(theme, out var themed)
                && themed is ResourceDictionary resources
                && resources.TryGetValue(key, out var brush))
            {
                return (Brush)brush;
            }
        }

        throw new ArgumentException($"No theme brush named {key}.", nameof(key));
    }
}
