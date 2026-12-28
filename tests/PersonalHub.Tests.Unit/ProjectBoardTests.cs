using PersonalHub.Core.Projects;

namespace PersonalHub.Tests.Unit;

public class ProjectBoardTests
{
    private static readonly DateOnly Day = new(2026, 3, 1);
    private static readonly Project Shed = new(Guid.CreateVersion7(), "Shed");
    private static readonly Milestone Walls = new(Guid.CreateVersion7(), Shed.Id, "Walls", Day.AddDays(9));
    private static readonly ProjectTask Plan = NewTask("Plan", ProjectTaskStatus.Done, 1);
    private static readonly ProjectTask Cut = NewTask("Cut wood", ProjectTaskStatus.InProgress, 3) with { MilestoneId = Walls.Id };
    private static readonly ProjectTask Buy = NewTask("Buy nails", ProjectTaskStatus.ToDo, null) with { MilestoneId = Walls.Id };
    private static readonly ProjectTask Build = NewTask("Build", ProjectTaskStatus.ToDo, 8) with { DependsOn = [Cut.Id, Buy.Id] };

    private static readonly ProjectsSnapshot Data = new()
    {
        Projects = [Shed],
        Milestones = [Walls],
        Tasks = [Plan, Cut, Buy, Build, new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Another project's task")],
        Journal = [new(Guid.CreateVersion7(), Day, "Started") { ProjectId = Shed.Id }],
        Commits = [new(Day.AddDays(2), Shed.Id, "first", "abc")],
    };

    private static ProjectTask NewTask(string title, ProjectTaskStatus status, int? days) =>
        new(Guid.CreateVersion7(), Shed.Id, title) { Status = status, Due = days is null ? null : Day.AddDays(days.Value) };

    [Fact]
    public void Ticking_a_task_updates_every_total_and_reports_the_record_to_save()
    {
        var board = new ProjectBoard(Shed, Data);
        ProjectTask? saved = null;
        board.TaskTicked += (_, t) => saved = t.Record;
        Assert.Equal((25.0, "Waiting on 2"), (board.Percent, board.Tasks[3].WaitingText));

        board.Tasks[1].IsDone = true;

        Assert.Equal((50.0, "Waiting on 1"), (board.Percent, board.Tasks[3].WaitingText));
        Assert.Equal(50.0, board.Milestones[0].Percent);
        Assert.Equal("In progress \u00B7 50%", board.Summary);
        Assert.Equal(Cut with { Status = ProjectTaskStatus.Done }, saved);
    }

    [Fact]
    public void Unticking_restores_the_earlier_status()
    {
        var tasks = new ProjectBoard(Shed, Data).Tasks;
        tasks[1].IsDone = true;
        tasks[1].IsDone = false;
        tasks[0].IsDone = false;

        Assert.Equal((ProjectTaskStatus.ToDo, ProjectTaskStatus.InProgress), (tasks[0].Status, tasks[1].Status));
    }

    [Fact]
    public void Filter_combines_status_and_text()
    {
        var board = new ProjectBoard(Shed, Data);
        Assert.Equal(4, board.Filter(null, " ").Count);
        Assert.Equal("Buy nails", Assert.Single(board.Filter(ProjectTaskStatus.ToDo, "NAIL")).Title);
        Assert.Empty(board.Filter(ProjectTaskStatus.Done, "nail"));
    }

    [Fact]
    public void Timeline_is_oldest_first_and_activity_newest_first()
    {
        var board = new ProjectBoard(Shed, Data);
        Assert.Equal(["Plan", "Cut wood", "Build", "Walls"], board.Timeline().Select(e => e.Title));
        Assert.Equal(["first", "Started"], board.Activity().Select(e => e.Title));
    }

    [Fact]
    public void Milestones_without_a_date_come_last_and_stay_off_the_timeline()
    {
        var someday = new Milestone(Guid.CreateVersion7(), Shed.Id, "Someday");
        var board = new ProjectBoard(Shed, Data with { Milestones = [someday, Walls] });
        Assert.Equal(["Walls", "Someday"], board.Milestones.Select(m => m.Name));
        Assert.DoesNotContain(board.Timeline(), e => e.Title == "Someday");
    }

    [Fact]
    public void Project_without_tasks_is_at_zero() =>
        Assert.Equal(0, new ProjectBoard(Shed, ProjectsSnapshot.Empty).Percent);

    [Fact]
    public void Tasks_cannot_end_up_waiting_for_each_other()
    {
        var after = NewTask("Paint", ProjectTaskStatus.ToDo, null) with { DependsOn = [Build.Id] };
        var data = Data with { Tasks = [.. Data.Tasks, after] };

        Assert.Equal(["Plan", "Buy nails"], data.PossibleDependencies(Cut).Select(t => t.Title));
        Assert.Equal(5, data.PossibleDependencies(NewTask("New", ProjectTaskStatus.ToDo, null)).Count);
    }

    [Fact]
    public void Each_project_has_its_own_journal_and_the_rest_is_personal()
    {
        var other = new Project(Guid.CreateVersion7(), "Other");
        JournalEntry Entry(string title, Guid? project) => new(Guid.CreateVersion7(), Day, title) { ProjectId = project };
        var data = new ProjectsSnapshot { Projects = [Shed, other], Journal = [Entry("mine", null), Entry("shed", Shed.Id), Entry("other", other.Id)] };

        Assert.Equal("shed", Assert.Single(new ProjectBoard(Shed, data).Journal).Title);
        Assert.Equal("mine", Assert.Single(data.PersonalJournal).Title);
    }
}
