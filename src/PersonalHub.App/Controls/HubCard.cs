using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PersonalHub.App.Controls;

/// <summary>A titled card that swaps its content for a short message when there is nothing to show.</summary>
public sealed partial class HubCard : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(HubCard), new PropertyMetadata(""));

    public static readonly DependencyProperty DetailProperty = DependencyProperty.Register(
        nameof(Detail), typeof(string), typeof(HubCard), new PropertyMetadata(""));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(HubCard), new PropertyMetadata(""));

    public static readonly DependencyProperty IsEmptyProperty = DependencyProperty.Register(
        nameof(IsEmpty), typeof(bool), typeof(HubCard), new PropertyMetadata(false, (d, _) => ((HubCard)d).ShowState()));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>Small text at the right of the title.</summary>
    public string Detail { get => (string)GetValue(DetailProperty); set => SetValue(DetailProperty, value); }

    public string EmptyText { get => (string)GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }

    public bool IsEmpty { get => (bool)GetValue(IsEmptyProperty); set => SetValue(IsEmptyProperty, value); }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        ShowState();
    }

    private void ShowState()
    {
        if (GetTemplateChild("Body") is UIElement body && GetTemplateChild("EmptyLabel") is UIElement empty)
        {
            body.Visibility = IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            empty.Visibility = IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
