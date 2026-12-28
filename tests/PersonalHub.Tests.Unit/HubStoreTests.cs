using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PersonalHub.Core;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Fitness;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;
using PersonalHub.Core.Vault;
using PersonalHub.Data;

namespace PersonalHub.Tests.Unit;

public sealed class HubStoreTests : IDisposable
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"PersonalHub-test-{Guid.NewGuid():N}");
    private HubStore _store;

    public HubStoreTests() => _store = HubStore.OpenFolder(_folder);

    public void Dispose()
    {
        _store.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (var file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal); // Git marks its files read-only.
        }

        Directory.Delete(_folder, recursive: true);
    }

    private static Guid Id() => Guid.CreateVersion7();

    [Fact]
    public void Every_kind_of_record_survives_a_restart_unchanged()
    {
        var project = new Project(Id(), "P") { Description = "d", Status = ProjectStatus.OnHold, Tags = ["a", "b"], TargetRelease = "v1", Due = Today, RepositoryFolder = "C:\\x" };
        var milestone = new Milestone(Id(), project.Id, "M", Today);
        var task = new ProjectTask(Id(), project.Id, "T") { Status = ProjectTaskStatus.InProgress, Due = Today, MilestoneId = milestone.Id };
        var next = new ProjectTask(Id(), project.Id, "N") { DependsOn = [task.Id] };
        var entry = new JournalEntry(Id(), Today, "J") { ProjectId = project.Id, Text = "text" };
        var undated = new Milestone(Id(), project.Id, "U");
        var folder = new VaultFolder(Id(), "F");
        var inner = new VaultFolder(Id(), "G") { ParentId = folder.Id };
        var document = new VaultDocument(Id(), "D") { FolderId = folder.Id, IsFavorite = true, Tags = ["t"], Created = DateTime.Now, Edited = DateTime.Now, Text = "caf\u00e9" };
        var body = new DocumentBody(document.Id, "{rtf}");
        var loan = new Account(Id(), "A", AccountKind.Loan) { Opening = -0.1m, Rate = 5.25m, Borrowed = 10m };
        var checking = new Account(Id(), "B", AccountKind.Checking);
        var transaction = new Transaction(Id(), Today, "X", TransactionKind.Transfer, 0.2m, checking.Id) { ToAccountId = loan.Id };
        var budget = new Budget(Id(), "C", 5m);
        var bill = new Bill(Id(), "B", 1.23m, Today, checking.Id) { Category = "C", Repeat = Repeat.Monthly, Day = 31 };
        var goal = new SavingsGoal(Id(), "G", 1m, 2m);
        var holding = new Holding(Id(), checking.Id, "H", 0.12345678m, 9.999m);
        var reminder = new Reminder(Id(), "R", Today) { Time = new(9, 30), Note = "n", Repeat = ReminderRepeat.Monthly, IsDone = true, Day = 31 };
        var split = new Transaction(Id(), Today, "S", TransactionKind.Expense, 3m, loan.Id) { Splits = [new("a", 1m), new("b", 2m)] };
        var share = new SavingsGoal(Id(), "S", 0m, 2m) { Share = 2.5m };
        var paycheck = new Paycheck(Id(), "P", 100m, Today, checking.Id) { Repeat = PayRepeat.FifteenthAndLast, TaxRate = 1.5m, SavingsRate = 2m, OtherDeductions = 3m, Day = 30 };
        var payday = new Payday(Id(), paycheck.Id, transaction.Id, 9m);
        var setAside = new SetAside(Id(), goal.Id, Today, -1m) { TransactionId = transaction.Id };
        var check = new StatementCheck(Id(), checking.Id, Today, -0.2m) { Transactions = [transaction.Id] };
        var trade = new HoldingTrade(Id(), holding.Id, Today, 0.5m, 3.1234m) { IsSale = true, Fees = 1m, WasCounted = true, TransactionId = transaction.Id };
        var price = new HoldingPrice(Id(), holding.Id, Today, 3.1234m);
        var day = new FitnessDay(Id(), Today) { Steps = 9_876, Weight = 81.646627m, Workout = WorkoutKind.Both };
        var emptyDay = new FitnessDay(Id(), Today.AddDays(1));
        var plan = new FitnessPlan(FitnessPlan.OnlyId) { StepGoal = 8_000, WorkoutsPerWeek = 4, GoalWeight = 77.5m, Unit = WeightUnit.Kilograms, LogReminder = null, WorkoutReminder = new(6, 45) };
        IRecord[] all =
        [
            project, milestone, task, next, entry, folder, document, body, loan, checking, transaction, budget, bill, goal, holding, reminder,
            undated, inner, split, share, paycheck, payday, setAside, check, trade, price, day, emptyDay, plan,
        ];

        _store.Save(all);
        _store.Dispose();
        SqliteConnection.ClearAllPools();
        _store = HubStore.OpenFolder(_folder);

        var projects = _store.Projects();
        var vault = _store.Vault();
        var finance = _store.Finance();
        IEnumerable<IRecord> loaded =
        [
            .. projects.Projects, .. projects.Milestones, .. projects.Tasks, .. projects.Journal, .. vault.Folders, .. vault.Documents,
            .. finance.Accounts, .. finance.Transactions, .. finance.Budgets, .. finance.Bills, .. finance.Goals, .. finance.Holdings, .. _store.Reminders(),
            .. finance.Paychecks, .. finance.Paydays, .. finance.SetAsides, .. finance.Checks, .. finance.Trades, .. finance.Prices,
            .. _store.Fitness().Days, _store.Fitness().Plan,
        ];
        var byId = loaded.ToDictionary(r => r.Id);
        Assert.Equal(all.Length - 1, byId.Count);
        Assert.All(all.Where(r => r is not DocumentBody), saved => Assert.Equivalent(saved, byId[saved.Id], strict: true));
        Assert.Equal("{rtf}", _store.BodyOf(document));
        Assert.Equal(-2.9m, finance.BalanceOf(loan));
    }

    [Fact]
    public void Saving_again_replaces_the_record()
    {
        var project = new Project(Id(), "Old") { Tags = ["one"] };
        _store.Save(project);
        _store.Save(project with { Name = "New", Tags = ["one", "two"] });

        var loaded = Assert.Single(_store.Projects().Projects);
        Assert.Equal(("New", 2), (loaded.Name, loaded.Tags.Count));
    }

    [Fact]
    public void A_failed_save_changes_nothing()
    {
        var good = new Budget(Id(), "Food", 1m);
        var broken = new Milestone(Id(), Id(), "No such project", Today);
        Assert.ThrowsAny<Exception>(() => _store.Save(good, broken));
        Assert.Empty(_store.Finance().Budgets);
    }

    [Fact]
    public void Deleting_cleans_up_what_pointed_at_the_record()
    {
        var project = new Project(Id(), "P");
        var milestone = new Milestone(Id(), project.Id, "M", Today);
        var first = new ProjectTask(Id(), project.Id, "1") { MilestoneId = milestone.Id };
        var second = new ProjectTask(Id(), project.Id, "2") { DependsOn = [first.Id] };
        var entry = new JournalEntry(Id(), Today, "J") { ProjectId = project.Id };
        var folder = new VaultFolder(Id(), "F");
        var document = new VaultDocument(Id(), "D") { FolderId = folder.Id };
        _store.Save(project, milestone, first, second, entry, folder, document);

        _store.Delete(milestone);
        Assert.All(_store.Projects().Tasks, t => Assert.Null(t.MilestoneId));
        _store.Delete(first);
        Assert.Empty(Assert.Single(_store.Projects().Tasks).DependsOn);
        _store.Delete(project);
        Assert.Empty(_store.Projects().Tasks);
        Assert.Null(Assert.Single(_store.Projects().Journal).ProjectId);
        _store.Delete(folder);
        Assert.Null(Assert.Single(_store.Vault().Documents).FolderId);
    }

    [Fact]
    public void Deleting_a_folder_moves_what_was_inside_up_one_level()
    {
        var top = new VaultFolder(Id(), "Top");
        var middle = new VaultFolder(Id(), "Middle") { ParentId = top.Id };
        var bottom = new VaultFolder(Id(), "Bottom") { ParentId = middle.Id };
        var document = new VaultDocument(Id(), "D") { FolderId = middle.Id };
        var deep = new VaultDocument(Id(), "E") { FolderId = bottom.Id };
        _store.Save(top, middle, bottom, document, deep);

        _store.Delete(middle);
        var vault = _store.Vault();
        Assert.Equal(["Top", "Top / Bottom"], vault.FolderTree().Select(f => f.Path));
        Assert.Equal(top.Id, vault.Documents.Single(d => d.Id == document.Id).FolderId);

        _store.Delete(top);
        vault = _store.Vault();
        Assert.Equal(["Bottom"], vault.FolderTree().Select(f => f.Path));
        Assert.Null(vault.Documents.Single(d => d.Id == document.Id).FolderId);
        Assert.Equal(bottom.Id, vault.Documents.Single(d => d.Id == deep.Id).FolderId);
    }

    [Fact]
    public void Upgrading_from_the_version_before_subfolders_keeps_every_record()
    {
        var folder = Path.Combine(_folder, "old");
        Directory.CreateDirectory(folder);
        var options = new DbContextOptionsBuilder<HubDb>().UseSqlite($"Data Source={Path.Combine(folder, "personalhub.db")}").Options;
        var (project, milestone, task, shelf, document) = (Id(), Id(), Id(), Id(), Id());
        using (var db = new HubDb(options))
        {
            db.GetService<IMigrator>().Migrate("20261227024521_FinanceTools");
            db.Database.ExecuteSql($"INSERT INTO Projects (Id, Name, Description, Status, Tags, TargetRelease, RepositoryFolder) VALUES ({project}, 'P', '', 'Active', '[]', '', '')");
            db.Database.ExecuteSql($"INSERT INTO Milestones (Id, ProjectId, Name, Due) VALUES ({milestone}, {project}, 'M', '2026-12-31')");
            db.Database.ExecuteSql($"INSERT INTO Tasks (Id, ProjectId, Title, Status, MilestoneId, DependsOn) VALUES ({task}, {project}, 'T', 'ToDo', {milestone}, '[]')");
            db.Database.ExecuteSql($"INSERT INTO Folders (Id, Name) VALUES ({shelf}, 'F')");
            db.Database.ExecuteSql($"INSERT INTO Documents (Id, Title, FolderId, IsFavorite, Tags, Created, Edited, Text) VALUES ({document}, 'D', {shelf}, 0, '[]', '2026-01-01 00:00:00', '2026-01-01 00:00:00', '')");
        }

        using var store = HubStore.OpenFolder(folder);
        var projects = store.Projects();
        Assert.Equal(new DateOnly(2026, 12, 31), Assert.Single(projects.Milestones).Due);
        Assert.Equal(milestone, Assert.Single(projects.Tasks).MilestoneId);
        var vault = store.Vault();
        Assert.Null(Assert.Single(vault.Folders).ParentId);
        Assert.Equal(shelf, Assert.Single(vault.Documents).FolderId);
        Assert.Empty(store.Fitness().Days);
        Assert.Equal(FitnessPlan.Default, store.Fitness().Plan);
    }

    [Fact]
    public void An_account_with_transactions_cannot_be_deleted()
    {
        var account = new Account(Id(), "A", AccountKind.Checking);
        _store.Save(account, new Transaction(Id(), Today, "x", TransactionKind.Expense, 1m, account.Id));

        Assert.True(_store.Finance().IsInUse(account));
        Assert.ThrowsAny<Exception>(() => _store.Delete(account));
        Assert.Single(_store.Finance().Accounts);
    }

    [Fact]
    public void Paying_a_bill_records_it_once_and_moves_it_on()
    {
        var checking = new Account(Id(), "A", AccountKind.Checking) { Opening = 100m };
        var card = new Account(Id(), "C", AccountKind.CreditCard) { Opening = -50m };
        var rent = new Bill(Id(), "Rent", 30m, new(2026, 1, 31), checking.Id) { Category = "Housing", Repeat = Repeat.Monthly };
        var payoff = new Bill(Id(), "Card", 20m, new(2026, 1, 5), checking.Id) { ToAccountId = card.Id };
        _store.Save(checking, card, rent, payoff);

        _store.PayBill(rent, rent.Payment(Id(), Today));
        _store.PayBill(payoff, payoff.Payment(Id(), Today));

        var finance = _store.Finance();
        Assert.Equal((50m, -30m), (finance.BalanceOf(checking), finance.BalanceOf(card)));
        Assert.Equal(30m, finance.Total(TransactionKind.Expense, Today, Today));
        var left = Assert.Single(finance.Bills);
        Assert.Equal(new DateOnly(2026, 2, 28), left.Due);
        Assert.Equal(new DateOnly(2026, 3, 31), left.Next()!.Due);
    }

    [Fact]
    public void Trades_change_the_units_and_carry_their_transfer()
    {
        var (bank, broker) = (new Account(Id(), "B", AccountKind.Checking) { Opening = 1_000m }, new Account(Id(), "I", AccountKind.Investment));
        var holding = new Holding(Id(), broker.Id, "H", 10m, 20m);
        _store.Save(bank, broker, holding);

        // Part of what was already entered: the units stay, and an old price does not replace the current one.
        _store.SaveTrade(new(Id(), holding.Id, Today.AddDays(-30), 10m, 15m) { WasCounted = true }, null);
        var line = Assert.Single(_store.Finance().HoldingLines);
        Assert.Equal((10m, 20m, 150m, 50m), (line.Holding.Units, line.Holding.Price, line.Cost, line.Gain));

        var trade = new HoldingTrade(Id(), holding.Id, Today, 2m, 25m) { Fees = 1m };
        var payment = new Transaction(Id(), Today, "Bought H", TransactionKind.Transfer, trade.Total, bank.Id) { ToAccountId = broker.Id };
        _store.SaveTrade(trade, payment);
        var finance = _store.Finance();
        Assert.Equal((949m, 12m, 201m), (finance.BalanceOf(bank), finance.Holdings[0].Units, finance.HoldingLines[0].Cost));

        // Correcting the price also corrects what was noted from it, and leaving out the transfer removes it.
        var saved = finance.Trades.Single(t => t.Id == trade.Id);
        _store.SaveTrade(saved with { Units = 3m, Price = 24m }, null);
        finance = _store.Finance();
        Assert.Empty(finance.Transactions);
        Assert.Equal((13m, 20m), (finance.Holdings[0].Units, finance.Holdings[0].Price)); // Today already had a price of its own.

        _store.SaveTrade(saved with { Units = 2m }, payment);
        _store.Delete(_store.Finance().Trades.Single(t => t.Id == trade.Id));
        finance = _store.Finance();
        Assert.Equal((0, 10m, 1_000m), (finance.Transactions.Count, finance.Holdings[0].Units, finance.BalanceOf(bank)));
    }

    [Fact]
    public void The_latest_price_is_the_price_of_the_holding()
    {
        var broker = new Account(Id(), "I", AccountKind.Investment);
        var holding = new Holding(Id(), broker.Id, "H", 1m, 20m);
        _store.Save(broker, holding);
        decimal Price() => _store.Finance().Holdings[0].Price;

        _store.SaveTrade(new(Id(), holding.Id, Today, 1m, 250m), null);
        Assert.Equal(250m, Price());
        _store.SaveTrade(_store.Finance().Trades[0] with { Price = 25m }, null);
        Assert.Equal((25m, 1), (Price(), _store.Finance().Prices.Count));
        _store.SavePrice(holding, Today.AddDays(-1), 24m, _store.Finance().Prices[0]);
        Assert.Equal((24m, 1), (Price(), _store.Finance().Prices.Count));
        _store.SavePrice(holding, Today, 30m);
        _store.Delete(_store.Finance().Prices[^1]);
        Assert.Equal(24m, Price());
    }

    [Fact]
    public void Deleting_an_income_deletes_what_was_set_aside_from_it()
    {
        var account = new Account(Id(), "A", AccountKind.Checking);
        var goal = new SavingsGoal(Id(), "G", 5m, 100m) { Share = 10 };
        var income = new Transaction(Id(), Today, "Job", TransactionKind.Income, 200m, account.Id);
        var paycheck = new Paycheck(Id(), "Job", 250m, Today, account.Id);
        _store.Save(account, goal, paycheck);
        _store.Save([income, new Payday(Id(), paycheck.Id, income.Id, 250m), .. _store.Finance().SharesOf(income)]);
        Assert.Equal((25m, -50m), (_store.Finance().SavedFor(goal), Assert.Single(_store.Finance().PaydayLines()).Difference));

        _store.Delete(income);
        Assert.Equal((5m, 0), (_store.Finance().SavedFor(goal), _store.Finance().Paydays.Count));
        Assert.Single(_store.Finance().Paychecks);
    }

    [Fact]
    public void Investments_are_worth_their_holdings_and_each_change_is_noted()
    {
        var account = new Account(Id(), "I", AccountKind.Investment) { Opening = 5m };
        _store.Save(account);
        Assert.Equal(5m, _store.Finance().InvestmentValue);
        var holding = new Holding(Id(), account.Id, "H", 2m, 10m);
        _store.Save(holding);
        _store.Save(holding with { Price = 12m });

        var finance = _store.Finance();
        Assert.Equal(24m, finance.InvestmentValue);
        Assert.Equal(new DatedAmount(Today, 24m), Assert.Single(finance.InvestmentHistory));
    }

    [Fact]
    public void Attached_files_are_copied_and_removed_with_their_document()
    {
        var original = Path.Combine(_folder, "note.txt");
        File.WriteAllText(original, "hello");
        var document = new VaultDocument(Id(), "D");
        _store.Save(document);

        var attachment = _store.Attach(document, original);
        File.Delete(original);

        Assert.Equal("hello", File.ReadAllText(_store.FileOf(attachment)));
        Assert.Equal(("note.txt", 5L), (Assert.Single(_store.AttachmentsOf(document)).Name, attachment.Bytes));
        _store.Delete(document);
        Assert.False(File.Exists(_store.FileOf(attachment)));
    }

    [Fact]
    public void Attached_files_are_searchable_with_their_notes_until_they_are_removed()
    {
        var original = Path.Combine(_folder, "trip.docx");
        using (var zip = System.IO.Compression.ZipFile.Open(original, System.IO.Compression.ZipArchiveMode.Create))
        using (var part = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
        {
            part.Write("<w:document xmlns:w='w'><w:p><w:r><w:t>Bring the pass</w:t></w:r><w:r><w:t>port</w:t></w:r></w:p></w:document>");
        }

        var document = new VaultDocument(Id(), "D");
        _store.Save(document);
        var attachment = _store.Attach(document, original);
        _store.ReadNewFiles();
        Assert.True(Assert.Single(_store.FileTexts()).Matches("PASSPORT"));

        var mark = new PdfMark(Id(), attachment.Id, 2) { Boxes = [new(0.1, 0.2, 0.3, 0.4)], Quote = "pass", Note = "Renew it" };
        _store.Save(mark);
        Assert.Equal((mark.Boxes[0], "Renew it"), (Assert.Single(_store.MarksOf(attachment)).Boxes[0], _store.MarksOf(attachment)[0].Note));
        Assert.True(Assert.Single(_store.FileTexts()).Matches("renew"));

        var found = new PersonalHub.Core.Search.RecordSearch(_store.Projects(), _store.Vault(), _store.Finance(), [], _store.FileTexts()).Find("passport");
        Assert.Equal(("Files", "trip.docx"), (Assert.Single(found).Name, found[0][0].Title));
        Assert.Contains("In D", found[0][0].Detail);
        Assert.Single(_store.Vault().Find(new(LibraryView.All), "passport", Today, _store.FileTexts()));

        _store.Delete(document);
        Assert.Empty(_store.FileTexts());
        Assert.Empty(_store.MarksOf(attachment));
    }

    [Fact]
    public void Links_show_from_both_documents_and_go_with_either()
    {
        VaultDocument a = new(Id(), "A"), b = new(Id(), "B"), c = new(Id(), "C");
        _store.Save(a, b, c);
        _store.Save(new DocumentLink(Id(), a.Id, b.Id), new DocumentLink(Id(), c.Id, a.Id));

        Assert.Equal(["B", "C"], _store.LinksOf(a).Select(l => l.Title));
        Assert.Equal("A", Assert.Single(_store.LinksOf(b)).Title);
        _store.Delete(b);
        Assert.Equal("C", Assert.Single(_store.LinksOf(a)).Title);
        Assert.NotNull(_store.Vault().Documents.SingleOrDefault(d => d.Id == a.Id));
    }

    [Fact]
    public void Sample_is_labelled_consistent_and_separate_from_real_records()
    {
        foreach (var day in (DateOnly[])[new(2026, 3, 1), Today, new(2026, 12, 31)])
        {
            using var sample = HubStore.OpenSample(day);
            var (projects, finance, vault, dashboard) = (sample.Projects(), sample.Finance(), sample.Vault(), sample.Dashboard(day));

            Assert.True(sample.IsSample);
            Assert.All(
                projects.Projects.Select(p => p.Name).Concat(vault.Documents.Select(d => d.Title)).Concat(finance.Accounts.Select(a => a.Name)),
                name => Assert.StartsWith("Sample", name));
            Assert.Equal("Sample setup task", projects.Tasks[0].Title);
            Assert.Equal(4, SampleData.Commits(projects, day).Count);
            Assert.Equal((21_120m, 15_500m, 3_630m), (finance.NetWorth, finance.InvestmentValue, finance.Liabilities));
            Assert.Equal(finance.InvestmentValue, finance.InvestmentTrend(day, 30)[^1].Amount);
            Assert.All(finance.Transactions, t => Assert.True(t.Date <= day));
            Assert.Equal((21_120m, 38, 3, 12), (dashboard.NetWorth, dashboard.Documents, dashboard.ActiveProjects, dashboard.OpenTasks));
            Assert.Equal(30, dashboard.CumulativeSpending().Count);
            Assert.NotEmpty(dashboard.Focus);
        }

        Assert.Empty(_store.Projects().Projects);
    }

    [Fact]
    public async Task Commits_are_read_from_a_real_repository()
    {
        var repository = Path.Combine(_folder, "repo with space");
        Directory.CreateDirectory(repository);
        var project = new Project(Id(), "P") { RepositoryFolder = repository };
        Assert.Contains("could not read", (await GitLog.ReadAsync(project)).Problem);

        Git(repository, "init", "-q");
        var empty = await GitLog.ReadAsync(project);
        Assert.Equal((0, null), (empty.Commits.Count, empty.Problem));
        Git(repository, "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", "caf\u00e9 | first");

        var (commits, problem) = await GitLog.ReadAsync(project);
        Assert.Null(problem);
        Assert.Equal(("caf\u00e9 | first", project.Id), (Assert.Single(commits).Message, commits[0].ProjectId));
        Assert.Contains("does not exist", (await GitLog.ReadAsync(project with { RepositoryFolder = repository + "x" })).Problem);
    }

    private static void Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var git = Process.Start(start)!;
        git.WaitForExit();
        Assert.Equal(0, git.ExitCode);
    }
}
