using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PersonalHub.App.Controls;
using PersonalHub.Core;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Vault;
using PersonalHub.Data;

namespace PersonalHub.App.Views;

public sealed record CommitRow(GitCommit Commit, string ProjectName);

public sealed partial class ProjectsPage : Page, INotifyPropertyChanged, IRecordPage, IPlacePage
{
    private MainWindow _shell = null!;
    private ProjectsSnapshot _data = ProjectsSnapshot.Empty;
    private Dictionary<Guid, (IReadOnlyList<GitCommit> Commits, string? Problem)> _git = [];
    private int _gitRead;

    public ProjectsPage()
    {
        InitializeComponent();
        HeaderFlow.Attach(Header);
        NothingYet.Show(NavigationCatalog.Find(NavigationCatalog.ProjectsKey)!);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The selected project, or null when there are none.</summary>
    public ProjectBoard? Current { get; private set; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _shell = (MainWindow)e.Parameter;
        SampleNotice.Attach(_shell);
        Reload();
        ReadGit();
    }

    private sealed record Spot(int PageTab, Guid? Project, int DetailTab);

    public object Place => new Spot(PageTabs.Items.IndexOf(PageTabs.SelectedItem), Current?.Project.Id, DetailTabs.Items.IndexOf(DetailTabs.SelectedItem));

    public void GoTo(object place)
    {
        var spot = (Spot)place;
        if (spot.PageTab >= 0) PageTabs.SelectedItem = PageTabs.Items[spot.PageTab];
        if (spot.DetailTab >= 0) DetailTabs.SelectedItem = DetailTabs.Items[spot.DetailTab];
        if (ProjectList.Items.OfType<ProjectBoard>().FirstOrDefault(b => b.Project.Id == spot.Project) is { } board) ProjectList.SelectedItem = board;
    }

    private void OnSampleChanged(object? sender, EventArgs e)
    {
        _git = [];
        Reload();
        ReadGit();
    }

    /// <summary>Reads the records again and shows them, keeping the selected project unless another is named.</summary>
    private void Reload(Guid? select = null)
    {
        _data = Read();
        var isEmpty = _data.Projects.Count == 0;
        NothingYet.Visibility = Display.VisibleIf(isEmpty);
        Filled.Visibility = Display.VisibleIf(!isEmpty);

        var id = select ?? Current?.Project.Id;
        var boards = _data.Projects.Select(p => new ProjectBoard(p, _data)).ToList();
        foreach (var board in boards) board.TaskTicked += OnTaskTicked;
        ProjectList.ItemsSource = boards;
        ProjectList.SelectedItem = boards.FirstOrDefault(b => b.Project.Id == id) ?? boards.FirstOrDefault();
        ListCard.IsEmpty = boards.Count == 0;
        MainCard.Visibility = SidePanel.Visibility = Display.VisibleIf(boards.Count > 0);

        var problems = _git.Values.Select(g => g.Problem).OfType<string>().ToList();
        CommitList.ItemsSource = _data.Commits.Select(c => new CommitRow(c, _data.ProjectName(c.ProjectId))).ToList();
        GitPanel.IsEmpty = _data.Commits.Count == 0 && problems.Count == 0;
        GitPanel.EmptyText = _data.Projects.Any(p => p.RepositoryFolder.Length > 0)
            ? "No commits yet." : "To see commits here, edit a project and choose its repository folder.";
        GitProblem.Message = string.Join("\n", problems);
        GitProblem.IsOpen = problems.Count > 0;
    }

    private ProjectsSnapshot Read() => _shell.Data.Projects() with
    {
        Commits = _git.Values.SelectMany(g => g.Commits).OrderByDescending(c => c.Date).ToList(),
    };

    /// <summary>Asks Git for each project's commits without holding up the page.</summary>
    private async void ReadGit()
    {
        var read = ++_gitRead;
        if (_shell.Data.IsSample)
        {
            _git = SampleData.Commits(_data, DateOnly.FromDateTime(DateTime.Now))
                .GroupBy(c => c.ProjectId).ToDictionary(g => g.Key, g => ((IReadOnlyList<GitCommit>)g.ToList(), (string?)null));
        }
        else
        {
            var projects = _data.Projects.Where(p => p.RepositoryFolder.Length > 0).ToList();
            var results = await Task.WhenAll(projects.Select(GitLog.ReadAsync));
            if (read != _gitRead) return;
            if (projects.Count == 0 && _git.Count == 0) return;
            _git = projects.Zip(results).ToDictionary(x => x.First.Id, x => x.Second);
        }

        Reload();
    }

    private void OnTaskTicked(object? sender, TaskItem task)
    {
        if (_shell.Try(() => _shell.Data.Save(task.Record))) _data = Read();
        else DispatcherQueue.TryEnqueue(() => Reload());
    }

    public async void Open(IRecord record)
    {
        PageTabs.SelectedItem = ProjectsTab;
        switch (record)
        {
            case Project p:
                Reload(p.Id);
                break;
            case ProjectTask t:
                Reload(t.ProjectId);
                DetailTabs.SelectedItem = TasksTab;
                await EditTask(t, isNew: false);
                break;
            case Milestone m:
                Reload(m.ProjectId);
                await EditMilestone(m, isNew: false);
                break;
            case JournalEntry j:
                Reload(j.ProjectId);
                DetailTabs.SelectedItem = JournalTab;
                await EditEntry(j, isNew: false);
                break;
        }
    }

    private async void OnNewProject(object sender, RoutedEventArgs e) => await EditProject(new(Guid.CreateVersion7(), ""), isNew: true);

    private async void OnEditProject(object sender, RoutedEventArgs e)
    {
        if (Current is not null) await EditProject(Current.Project, isNew: false);
    }

    private async Task EditProject(Project project, bool isNew)
    {
        var form = new FormDialog(_shell, isNew ? "New project" : "Edit project", canDelete: !isNew);
        var name = form.AddText("Name", project.Name, required: true);
        var description = form.AddText("Description", project.Description);
        var status = form.AddChoice("Status", Enum.GetValues<ProjectStatus>().Select(ProjectBoard.StatusName), (int)project.Status);
        var tags = form.AddText("Tags, separated by commas", string.Join(", ", project.Tags));
        var release = form.AddText("Target release", project.TargetRelease);
        var due = form.AddDate("Due (optional)", project.Due);
        var repository = form.AddFolder("Repository folder, for Git activity", project.RepositoryFolder);
        form.AddCheck(() => repository().Length > 0 && !Directory.Exists(repository()) ? "That repository folder does not exist." : null);
        var saved = await Edit(form, project, () => project with
        {
            Name = name(),
            Description = description(),
            Status = (ProjectStatus)status(),
            Tags = VaultDocument.ParseTags(tags()),
            TargetRelease = release(),
            Due = due(),
            RepositoryFolder = repository(),
        }, project.Name, "Its tasks and milestones will be deleted too. Its journal entries move to your personal Journal. This cannot be undone.");
        if (!saved) return;
        if (isNew) PageTabs.SelectedItem = ProjectsTab;
        ReadGit();
    }

    private async void OnNewTask(object sender, RoutedEventArgs e)
    {
        if (Current is not null) await EditTask(new(Guid.CreateVersion7(), Current.Project.Id, ""), isNew: true);
    }

    private async void OnTaskClicked(object sender, ItemClickEventArgs e) => await EditTask(((TaskItem)e.ClickedItem).Record, isNew: false);

    private async Task EditTask(ProjectTask task, bool isNew)
    {
        var milestones = _data.Milestones.Where(m => m.ProjectId == task.ProjectId).OrderBy(m => m.Due ?? DateOnly.MaxValue).ToList();
        var others = _data.PossibleDependencies(task);
        var form = new FormDialog(_shell, isNew ? "New task" : "Edit task", canDelete: !isNew);
        var title = form.AddText("Task", task.Title, required: true);
        var status = form.AddChoice("Status", ["To do", "In progress", "Done"], (int)task.Status);
        var due = form.AddDate("Due (optional)", task.Due);
        var milestone = form.AddChoice("Milestone", milestones.Select(m => m.Name).Prepend("None"), milestones.FindIndex(m => m.Id == task.MilestoneId) + 1);
        var dependsOn = form.AddChecks("Can only start after", others.Select(t => (t.Title, task.DependsOn.Contains(t.Id))).ToList());
        await Edit(form, task, () => task with
        {
            Title = title(),
            Status = (ProjectTaskStatus)status(),
            Due = due(),
            MilestoneId = milestone() == 0 ? null : milestones[milestone() - 1].Id,
            DependsOn = dependsOn().Select(i => others[i].Id).ToList(),
        }, task.Title);
    }

    private async void OnNewMilestone(object sender, RoutedEventArgs e)
    {
        if (Current is not null) await EditMilestone(new(Guid.CreateVersion7(), Current.Project.Id, ""), isNew: true);
    }

    private async void OnMilestoneClicked(object sender, ItemClickEventArgs e) => await EditMilestone(((MilestoneItem)e.ClickedItem).Record, isNew: false);

    private async void OnEditMilestone(object sender, RoutedEventArgs e) => await EditMilestone(((MilestoneItem)((FrameworkElement)sender).Tag).Record, isNew: false);

    private async Task EditMilestone(Milestone milestone, bool isNew)
    {
        var form = new FormDialog(_shell, isNew ? "New milestone" : "Edit milestone", canDelete: !isNew);
        var name = form.AddText("Name", milestone.Name, required: true);
        var due = form.AddDate("Due (optional)", milestone.Due);
        await Edit(form, milestone, () => milestone with { Name = name(), Due = due() },
            milestone.Name, "Its tasks are kept. This cannot be undone.");
    }

    private async void OnNewEntry(object sender, RoutedEventArgs e)
    {
        if (Current is null) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        await EditEntry(new(Guid.CreateVersion7(), today, "") { ProjectId = Current.Project.Id }, isNew: true);
    }

    private async void OnEntryOpened(object? sender, JournalEntry entry) => await EditEntry(entry, isNew: false);

    private async Task EditEntry(JournalEntry entry, bool isNew)
    {
        if (await JournalView.EditAsync(_shell, entry, isNew)) Reload();
    }

    private async Task<bool> Edit(FormDialog form, IRecord record, Func<IRecord> edited, string name, string deleteNote = "This cannot be undone.")
    {
        var changed = await form.EditAsync(record, edited, name, deleteNote);
        if (changed) Reload(record is Project ? record.Id : null);
        return changed;
    }

    private void OnProjectSelected(object sender, SelectionChangedEventArgs e)
    {
        Current = ProjectList.SelectedItem as ProjectBoard;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
        _shell.NotePlace();
        if (Current is null)
        {
            return;
        }

        ReleaseText.Text = Current.Project.TargetRelease is { Length: > 0 } release ? release : "Not set";
        DueText.Text = Display.LongDate(Current.Project.Due);
        MilestonesCard.IsEmpty = Current.Milestones.Count == 0;
        NoMilestonesText.Visibility = Display.VisibleIf(Current.Milestones.Count == 0);
        var git = _git.GetValueOrDefault(Current.Project.Id);
        RecentCommits.ItemsSource = git.Commits?.Take(3).ToList();
        CommitsCard.IsEmpty = git.Commits is not { Count: > 0 };
        CommitsCard.EmptyText = git.Problem ?? (Current.Project.RepositoryFolder.Length == 0 ? "No repository folder set." : "No commits yet.");
        ShowDetail();
    }

    private void OnPageTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        ProjectsPanel.Visibility = Display.VisibleIf(sender.SelectedItem == ProjectsTab);
        GitPanel.Visibility = Display.VisibleIf(sender.SelectedItem == GitTab);
        _shell?.NotePlace(); // The first tab is chosen before there is a window.
    }

    private void OnDetailTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        ShowDetail();
        _shell?.NotePlace();
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e) => ShowTasks();

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ShowTasks();

    private void ShowDetail()
    {
        if (Current is null)
        {
            return;
        }

        var tab = DetailTabs.SelectedItem;
        TasksPanel.Visibility = Display.VisibleIf(tab == TasksTab);
        MilestonesPanel.Visibility = Display.VisibleIf(tab == MilestonesTab);
        JournalPanel.Visibility = Display.VisibleIf(tab == JournalTab);
        EventsPanel.Visibility = Display.VisibleIf(tab == TimelineTab || tab == ActivityTab);
        if (tab == TasksTab)
        {
            ShowTasks();
            return;
        }

        if (tab == MilestonesTab) return; // Its list follows the selected project by itself.

        if (tab == JournalTab)
        {
            Entries.Show(Current.Journal, "No journal entries for this project yet.");
            return;
        }

        var (events, emptyText) = tab == ActivityTab ? (Current.Activity(), "No activity yet.")
            : (Current.Timeline(), "Nothing has a date yet.");
        EventList.ItemsSource = events;
        NoEventsText.Text = events.Count == 0 ? emptyText : "";
        NoEventsText.Visibility = Display.VisibleIf(events.Count == 0);
    }

    private void ShowTasks()
    {
        // SelectionChanged fires while the page is still being built.
        if (Current is null || TaskList is null)
        {
            return;
        }

        ProjectTaskStatus? status = StatusFilter.SelectedIndex > 0 ? (ProjectTaskStatus)(StatusFilter.SelectedIndex - 1) : null;
        var tasks = Current.Filter(status, TaskSearch.Text);
        TaskList.ItemsSource = tasks;
        NoTasksText.Text = Current.Tasks.Count == 0 ? "No tasks yet." : "No tasks match.";
        NoTasksText.Visibility = Display.VisibleIf(tasks.Count == 0);
    }

    /// <summary>Three columns when wide, the side panel under the tasks when medium, one column when narrow.</summary>
    private void OnPanelSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isWide = e.NewSize.Width >= 1040;
        var isNarrow = e.NewSize.Width < 700;
        ProjectsPanel.ColumnDefinitions[0].Width = new GridLength(isNarrow ? 0 : 240);
        ProjectsPanel.ColumnDefinitions[2].Width = new GridLength(isWide ? 280 : 0);
        ProjectsPanel.ColumnSpacing = isNarrow ? 0 : 16;

        Grid.SetColumnSpan(ListCard, isNarrow ? 3 : 1);
        Arrange(MainCard, isNarrow ? 1 : 0, isNarrow ? 0 : 1, isNarrow ? 3 : isWide ? 1 : 2);
        Arrange(SidePanel, isNarrow ? 2 : isWide ? 0 : 1, isNarrow ? 0 : isWide ? 2 : 1, isNarrow ? 3 : isWide ? 1 : 2);
        Grid.SetRowSpan(ListCard, isNarrow ? 1 : 3);
    }

    private static void Arrange(FrameworkElement element, int row, int column, int columnSpan)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
    }
}
