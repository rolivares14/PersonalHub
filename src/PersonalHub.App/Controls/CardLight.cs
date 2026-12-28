using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace PersonalHub.App.Controls;

/// <summary>
/// Lights a card for as long as the mouse is anywhere on it: orange, or without color when the card
/// has things of its own to click, since those turn orange themselves. The card style switches this on.
/// </summary>
public static class CardLight
{
    public static readonly DependencyProperty FollowsMouseProperty = DependencyProperty.RegisterAttached(
        "FollowsMouse", typeof(bool), typeof(CardLight), new PropertyMetadata(false, OnChanged));

    public static bool GetFollowsMouse(DependencyObject card) => (bool)card.GetValue(FollowsMouseProperty);

    public static void SetFollowsMouse(DependencyObject card, bool value) => card.SetValue(FollowsMouseProperty, value);

    public static readonly DependencyProperty IsOneButtonProperty = DependencyProperty.RegisterAttached(
        "IsOneButton", typeof(bool), typeof(CardLight), new PropertyMetadata(false));

    /// <summary>True when clicking anywhere on the card does the same thing.</summary>
    public static bool GetIsOneButton(DependencyObject card) => (bool)card.GetValue(IsOneButtonProperty);

    public static void SetIsOneButton(DependencyObject card, bool value) => card.SetValue(IsOneButtonProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (Border)d;
        card.PointerEntered -= OnEntered;
        card.PointerExited -= OnLeft;
        card.PointerCanceled -= OnLeft;
        card.Unloaded -= OnUnloaded;
        if (!(bool)e.NewValue) return;
        card.PointerEntered += OnEntered;
        card.PointerExited += OnLeft;
        card.PointerCanceled += OnLeft;
        card.Unloaded += OnUnloaded;
    }

    private static void OnEntered(object sender, PointerRoutedEventArgs e)
    {
        var card = (Border)sender;
        SetStyle(card, !GetIsOneButton(card) && HasClickable(card) ? "HubHoverCardStyle" : "HubLitCardStyle");
    }

    private static void OnLeft(object sender, PointerRoutedEventArgs e) => SetStyle((Border)sender, "HubCardStyle");

    private static void OnUnloaded(object sender, RoutedEventArgs e) => SetStyle((Border)sender, "HubCardStyle");

    // Whole styles are swapped, so a card keeps following the theme while the mouse is on it.
    private static void SetStyle(Border card, string key) => card.Style = (Style)Application.Current.Resources[key];

    // Looked up each time, because lists fill and tabs change while a card is on screen.
    private static bool HasClickable(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { Visibility: Visibility.Collapsed }) continue;
            // Scroll bars are built from repeat buttons, so those do not count.
            if (child is Button or ToggleButton or HyperlinkButton or SelectorItem or SelectorBarItem or ComboBox or ToggleSwitch or TextBox or RichEditBox) return true;
            if (HasClickable(child)) return true;
        }
        return false;
    }
}
