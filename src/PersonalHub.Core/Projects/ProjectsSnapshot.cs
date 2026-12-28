namespace PersonalHub.Core.Projects;

public enum ProjectStatus { Active, OnHold, Completed }

public enum ProjectTaskStatus { ToDo, InProgress, Done }

public sealed record Project(Guid Id, string Name) : IRecord
{
    public string Description { get; init; } = "";
    public ProjectStatus Status { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public string TargetRelease { get; init; } = "";
    public DateOnly? Due { get; init; }

    /// <summary>A local Git repository to list commits from, or blank.</summary>
    public string RepositoryFolder { get; init; } = "";
}

public sealed record Milestone(Guid Id, Guid ProjectId, string Name, DateOnly? Due = null) : IRecord;

public sealed record ProjectTask(Guid Id, Guid ProjectId, string Title) : IRecord
{
    public ProjectTaskStatus Status { get; init; }
    public DateOnly? Due { get; init; }
    public Guid? MilestoneId { get; init; }

    /// <summary>Tasks in the same project that have to be finished first.</summary>
    public IReadOnlyList<Guid> DependsOn { get; init; } = [];
}

/// <summary>An entry in a project's coding journal, or in the personal journal when it has no project.</summary>
public sealed record JournalEntry(Guid Id, DateOnly Date, string Title) : IRecord
{
    public Guid? ProjectId { get; init; }
    public string Text { get; init; } = "";

    public override string ToString() => Title;
}

/// <summary>Read from Git each time, never saved.</summary>
public sealed record GitCommit(DateOnly Date, Guid ProjectId, string Message, string ShortHash);

/// <summary>Everything the Projects and Journal pages show. Lists are in the order the records were added.</summary>
public sealed record ProjectsSnapshot
{
    public static ProjectsSnapshot Empty { get; } = new();

    public IReadOnlyList<Project> Projects { get; init; } = [];
    public IReadOnlyList<Milestone> Milestones { get; init; } = [];
    public IReadOnlyList<ProjectTask> Tasks { get; init; } = [];
    public IReadOnlyList<JournalEntry> Journal { get; init; } = [];
    public IReadOnlyList<GitCommit> Commits { get; init; } = [];

    public IReadOnlyList<JournalEntry> PersonalJournal => Journal.Where(j => j.ProjectId is null).ToList();

    public int ActiveProjects => Projects.Count(p => p.Status == ProjectStatus.Active);
    public int OpenTasks => Tasks.Count(t => t.Status != ProjectTaskStatus.Done);

    public string ProjectName(Guid? id) => Projects.FirstOrDefault(p => p.Id == id)?.Name ?? "";

    /// <summary>Tasks this one could wait for without the two ending up waiting for each other.</summary>
    public IReadOnlyList<ProjectTask> PossibleDependencies(ProjectTask task)
    {
        var blocked = new HashSet<Guid> { task.Id };
        while (Tasks.Any(t => t.DependsOn.Any(blocked.Contains) && blocked.Add(t.Id)))
        {
        }

        return Tasks.Where(t => t.ProjectId == task.ProjectId && !blocked.Contains(t.Id)).ToList();
    }
}
