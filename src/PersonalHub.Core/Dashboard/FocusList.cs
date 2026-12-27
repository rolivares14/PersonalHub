using System.ComponentModel;

namespace PersonalHub.Core.Dashboard;

/// <summary>A focus task that can be ticked on screen.</summary>
public sealed class FocusItem(FocusTask task) : INotifyPropertyChanged
{
    private bool _isDone = task.IsDone;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id => task.Id;

    public string Title => task.Title;

    public bool IsDone
    {
        get => _isDone;
        set
        {
            if (_isDone == value) return;
            _isDone = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDone)));
        }
    }
}

/// <summary>The week's tasks plus the progress derived from them.</summary>
public sealed class FocusList : INotifyPropertyChanged
{
    public FocusList(IEnumerable<FocusTask> tasks)
    {
        Items = tasks.Select(t => new FocusItem(t)).ToList();
        foreach (var item in Items)
        {
            item.PropertyChanged += (_, _) =>
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
                Ticked?.Invoke(this, item);
            };
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<FocusItem>? Ticked;

    public IReadOnlyList<FocusItem> Items { get; }

    public int DoneCount => Items.Count(i => i.IsDone);

    public double Percent => Items.Count == 0 ? 0 : 100.0 * DoneCount / Items.Count;

    public string Summary => Items.Count == 0 ? "" : $"{DoneCount} of {Items.Count} completed";
}
