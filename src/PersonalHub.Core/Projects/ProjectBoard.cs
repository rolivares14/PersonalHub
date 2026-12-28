using System.ComponentModel;

namespace PersonalHub.Core.Projects;

/// <summary>One dated line in a project's Timeline or Activity list.</summary>
public sealed record ProjectEvent(DateOnly Date, string Kind, string Title);

public sealed class TaskItem(ProjectTask task) : INotifyPropertyChanged
{
    private ProjectTaskStatus _status = task.Status;
    private string _waitingText = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The task as it should be saved, including a tick made on screen.</summary>
    public ProjectTask Record => task with { Status = _status };
    public Guid Id => task.Id;
    public string Title => task.Title;
    public DateOnly? Due => task.Due;
    public ProjectTaskStatus Status => _status;

    /// <summary>Names how many unfinished tasks this one depends on, or is blank.</summary>
    public string WaitingText
    {
        get => _waitingText;
        internal set
        {
            if (_waitingText == value) return;
            _waitingText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WaitingText)));
        }
    }

    /// <summary>Unticking returns the task to the state it had before it was done.</summary>
    public bool IsDone
    {
        get => _status == ProjectTaskStatus.Done;
        set
        {
            if (IsDone == value) return;
            _status = value ? ProjectTaskStatus.Done
                : task.Status == ProjectTaskStatus.Done ? ProjectTaskStatus.ToDo
                : task.Status;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDone)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }

    public override string ToString() => Title;
}

public sealed class MilestoneItem(Milestone milestone, IReadOnlyList<TaskItem> tasks) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Milestone Record => milestone;
    public string Name => milestone.Name;
    public DateOnly? Due => milestone.Due;
    public double Percent => ProjectBoard.PercentDone(tasks);

    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Percent)));

    public override string ToString() => Name;
}

/// <summary>A project on screen: its tasks can be ticked and every total follows.</summary>
public sealed class ProjectBoard : INotifyPropertyChanged
{
    private readonly ProjectsSnapshot _source;

    public ProjectBoard(Project project, ProjectsSnapshot source)
    {
        _source = source;
        Project = project;
        Tasks = source.Tasks.Where(t => t.ProjectId == project.Id).Select(t => new TaskItem(t)).ToList();
        Milestones = source.Milestones
            .Where(m => m.ProjectId == project.Id)
            .OrderBy(m => m.Due ?? DateOnly.MaxValue)
            .Select(m => new MilestoneItem(m, Tasks.Where(t => t.Record.MilestoneId == m.Id).ToList()))
            .ToList();
        foreach (var task in Tasks)
        {
            task.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(TaskItem.Status)) return;
                Refresh();
                TaskTicked?.Invoke(this, task);
            };
        }

        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<TaskItem>? TaskTicked;

    public Project Project { get; }
    public string Name => Project.Name;
    public IReadOnlyList<TaskItem> Tasks { get; }
    public IReadOnlyList<MilestoneItem> Milestones { get; }
    public IReadOnlyList<JournalEntry> Journal => _source.Journal.Where(j => j.ProjectId == Project.Id).ToList();
    public double Percent => PercentDone(Tasks);
    public string Summary => $"{StatusName(Project.Status)} \u00B7 {Percent:0}%";

    public static string StatusName(ProjectStatus status) => status switch
    {
        ProjectStatus.OnHold => "On hold",
        ProjectStatus.Completed => "Completed",
        _ => "In progress",
    };

    public static double PercentDone(IReadOnlyCollection<TaskItem> tasks) =>
        tasks.Count == 0 ? 0 : 100.0 * tasks.Count(t => t.IsDone) / tasks.Count;

    public IReadOnlyList<TaskItem> Filter(ProjectTaskStatus? status, string? text)
    {
        var query = text?.Trim() ?? "";
        return Tasks
            .Where(t => status is null || t.Status == status)
            .Where(t => t.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
    }

    /// <summary>Milestones and tasks that have a date, earliest first.</summary>
    public IReadOnlyList<ProjectEvent> Timeline() =>
        Milestones.Where(m => m.Due is not null).Select(m => new ProjectEvent(m.Due!.Value, "Milestone", m.Name))
            .Concat(Tasks.Where(t => t.Due is not null).Select(t => new ProjectEvent(t.Due!.Value, "Task", t.Title)))
            .OrderBy(e => e.Date)
            .ToList();

    /// <summary>This project's journal entries and commits, newest first.</summary>
    public IReadOnlyList<ProjectEvent> Activity() =>
        Journal.Select(j => new ProjectEvent(j.Date, "Journal", j.Title))
            .Concat(_source.Commits.Where(c => c.ProjectId == Project.Id).Select(c => new ProjectEvent(c.Date, "Commit", c.Message)))
            .OrderByDescending(e => e.Date)
            .ToList();

    public override string ToString() => Name;

    private void Refresh()
    {
        foreach (var task in Tasks)
        {
            var open = task.IsDone ? 0 : Tasks.Count(t => !t.IsDone && task.Record.DependsOn.Contains(t.Id));
            task.WaitingText = open == 0 ? "" : $"Waiting on {open}";
        }

        foreach (var milestone in Milestones) milestone.Refresh();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
