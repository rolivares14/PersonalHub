using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PersonalHub.Core.Projects;

namespace PersonalHub.App.Controls;

public sealed partial class StatusBadge : UserControl
{
    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(ProjectTaskStatus), typeof(StatusBadge),
        new PropertyMetadata(ProjectTaskStatus.ToDo, (d, _) => ((StatusBadge)d).ShowStatus()));

    public StatusBadge() => InitializeComponent();

    public ProjectTaskStatus Status
    {
        get => (ProjectTaskStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    private void ShowStatus()
    {
        ToDo.Visibility = Display.VisibleIf(Status == ProjectTaskStatus.ToDo);
        InProgress.Visibility = Display.VisibleIf(Status == ProjectTaskStatus.InProgress);
        Done.Visibility = Display.VisibleIf(Status == ProjectTaskStatus.Done);
    }
}
