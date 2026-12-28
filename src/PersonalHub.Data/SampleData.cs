using PersonalHub.Core.Finance;
using PersonalHub.Core.Fitness;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;
using PersonalHub.Core.Vault;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace PersonalHub.Data;

/// <summary>Made-up records for trying the app out. They only ever go into the in-memory sample database.</summary>
public static class SampleData
{
    private const string GuideText = """
        This made-up document shows how headings, text, and lists look on the page.
        ## Overview
        - First sample point
        - Second sample point, a little longer than the others so that wrapping can be judged on a narrow window
        - Third sample point
        ## Details
        Select some words and use the toolbar to make them bold, italic, or underlined, or turn a line into a heading or a list.
        ### A smaller heading
        Everything you type is saved as you go. In the sample, it is gone once you turn the sample off.
        """;

    /// <summary>Commits cannot come from a real repository here, so these stand in for them.</summary>
    public static IReadOnlyList<GitCommit> Commits(ProjectsSnapshot projects, DateOnly today)
    {
        Guid Named(string name) => projects.Projects.FirstOrDefault(p => p.Name == name)?.Id ?? Guid.Empty;
        return new List<GitCommit>
        {
            new(today, Named("Sample project A"), "Sample commit: adjust layout", "0000001"),
            new(today.AddDays(-1), Named("Sample project A"), "Sample commit: add storage", "0000002"),
            new(today.AddDays(-4), Named("Sample project C"), "Sample commit: first version", "0000003"),
            new(today.AddDays(-6), Named("Sample project A"), "Sample commit: set up project", "0000004"),
        }.Where(c => c.ProjectId != Guid.Empty).ToList();
    }

    internal static List<object> Records(DateOnly today)
    {
        var records = new List<object>();
        AddProjects(records, today);
        AddVault(records, today);
        AddFinance(records, today);
        AddFitness(records, today);
        return records;
    }

    /// <summary>Over a year of days, so that every view of the history has something in it.</summary>
    private static void AddFitness(List<object> records, DateOnly today)
    {
        records.Add(new FitnessPlan(FitnessPlan.OnlyId) { Unit = WeightUnit.Pounds, GoalWeight = Weights.ToKilograms(170m, WeightUnit.Pounds) });
        for (var ago = 420; ago >= 0; ago--)
        {
            if (ago % 23 == 5) continue; // A day that was not logged.
            Add(records, id => new FitnessDay(id, today.AddDays(-ago))
            {
                Steps = ago == 0 ? 6_400 : 5_500 + (ago * 1_373 % 6_500),
                Weight = ago % 7 == 0 ? Weights.ToKilograms(176m + (ago / 30m) + (ago % 3 * 0.4m), WeightUnit.Pounds) : null,
                Workout = (ago % 7) switch { 1 => WorkoutKind.Weights, 3 => WorkoutKind.Cardio, 5 => ago % 2 == 0 ? WorkoutKind.Both : null, _ => null },
            });
        }
    }

    /// <summary>IDs one millisecond apart, so that records keep the order they are written in here.</summary>
    private static Guid NextId(List<object> records) =>
        Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddYears(50).AddMilliseconds(records.Count));

    private static T Add<T>(List<object> records, Func<Guid, T> create)
        where T : class
    {
        var record = create(NextId(records));
        records.Add(record);
        return record;
    }

    private static void AddProjects(List<object> records, DateOnly today)
    {
        Project NewProject(string name, string description, ProjectStatus status, params string[] tags) =>
            Add(records, id => new Project(id, name) { Description = description, Status = status, Tags = tags });
        Milestone NewMilestone(Project p, string name, int? days) =>
            Add(records, id => new Milestone(id, p.Id, name, days is null ? null : today.AddDays(days.Value)));
        ProjectTask NewTask(Project p, string title, ProjectTaskStatus status, int? days = null, Milestone? milestone = null, params ProjectTask[] after) =>
            Add(records, id => new ProjectTask(id, p.Id, title)
            {
                Status = status,
                Due = days is null ? null : today.AddDays(days.Value),
                MilestoneId = milestone?.Id,
                DependsOn = after.Select(t => t.Id).ToList(),
            });

        var a = Add(records, id => new Project(id, "Sample project A")
        {
            Description = "A made-up project with tasks at every stage.",
            Tags = ["Sample", "Desktop"],
            TargetRelease = "v1.0",
            Due = today.AddDays(40),
        });
        var first = NewMilestone(a, "Sample milestone 1", -5);
        var second = NewMilestone(a, "Sample milestone 2", 14);
        var third = NewMilestone(a, "Sample milestone 3", 40);
        NewTask(a, "Sample setup task", ProjectTaskStatus.Done, -12, first);
        NewTask(a, "Sample design task", ProjectTaskStatus.Done, -8, first);
        NewTask(a, "Sample layout task", ProjectTaskStatus.Done, -2, second);
        var build = NewTask(a, "Sample build task", ProjectTaskStatus.InProgress, 4, second);
        var storage = NewTask(a, "Sample storage task", ProjectTaskStatus.InProgress, 9, second);
        var review = NewTask(a, "Sample review task", ProjectTaskStatus.ToDo, 16, third, build, storage);
        var testing = NewTask(a, "Sample testing task", ProjectTaskStatus.ToDo, 24, third, review);
        NewTask(a, "Sample release task", ProjectTaskStatus.ToDo, null, third, testing);

        var b = NewProject("Sample project B", "A second made-up project.", ProjectStatus.Active, "Sample", "Writing");
        var draft = NewMilestone(b, "Sample draft", 10);
        NewTask(b, "Sample outline", ProjectTaskStatus.Done, -3, draft);
        var firstDraft = NewTask(b, "Sample first draft", ProjectTaskStatus.InProgress, 6, draft);
        var edits = NewTask(b, "Sample edits", ProjectTaskStatus.ToDo, 12, null, firstDraft);
        NewTask(b, "Sample final read", ProjectTaskStatus.ToDo, 18, null, edits);

        var c = NewProject("Sample project C", "A made-up project that has just started.", ProjectStatus.Active, "Sample");
        NewTask(c, "Sample research", ProjectTaskStatus.InProgress, 2);
        NewTask(c, "Sample shortlist", ProjectTaskStatus.ToDo, 8);
        NewTask(c, "Sample decision", ProjectTaskStatus.ToDo, 15);

        var d = NewProject("Sample project D", "A made-up project on hold.", ProjectStatus.OnHold, "Sample");
        NewMilestone(d, "Sample milestone without a date", null);
        NewTask(d, "Sample first step", ProjectTaskStatus.Done);
        NewTask(d, "Sample next step", ProjectTaskStatus.ToDo);

        var e = NewProject("Sample project E", "A made-up finished project.", ProjectStatus.Completed, "Sample");
        NewTask(e, "Sample only task", ProjectTaskStatus.Done, -30);

        Add(records, id => new Reminder(id, "Sample overdue reminder", today.AddDays(-1)));
        Add(records, id => new Reminder(id, "Sample reminder for today", today) { Note = "A made-up note." });
        Add(records, id => new Reminder(id, "Sample weekly reminder", today.AddDays(3)) { Time = new(9, 0), Repeat = ReminderRepeat.Weekly });
        Add(records, id => new Reminder(id, "Sample later reminder", today.AddDays(20)));
        Add(records, id => new Reminder(id, "Sample finished reminder", today.AddDays(-3)) { IsDone = true });

        Add(records, id => new JournalEntry(id, today, "Sample entry about today")
        {
            ProjectId = a.Id,
            Text = "A made-up note on what was finished and what comes next.",
        });
        Add(records, id => new JournalEntry(id, today.AddDays(-2), "Sample entry about writing")
        {
            ProjectId = b.Id,
            Text = "A made-up note with a little more text, long enough to wrap onto a second line when the window is narrow so the layout can be judged.",
        });
        Add(records, id => new JournalEntry(id, today.AddDays(-5), "Sample entry about a decision")
        {
            ProjectId = a.Id,
            Text = "A made-up note recording why one option was chosen over another.",
        });
        Add(records, id => new JournalEntry(id, today.AddDays(-1), "Sample personal entry")
        {
            Text = "A made-up entry in the personal journal, which is separate from the projects.",
        });
        Add(records, id => new JournalEntry(id, today.AddDays(-8), "Sample weekend entry") { Text = "Another made-up personal entry." });
    }

    public static byte[] Pdf(string title)
    {
        var pdf = new PdfDocumentBuilder();
        var normal = pdf.AddStandard14Font(Standard14Font.Helvetica);
        var bold = pdf.AddStandard14Font(Standard14Font.HelveticaBold);
        for (var number = 1; number <= 3; number++)
        {
            var page = pdf.AddPage(PageSize.A4);
            page.AddText(number == 1 ? title : $"{title}, page {number}", 24, new(56, 760), bold);
            string[] lines =
            [
                "This is a made-up page for trying out the PDF reader.",
                "Drag over any words to highlight them, with or without a note.",
                "Highlights are listed beside the page, and a click takes you to them.",
                "The words in this file can also be found from the search box.",
            ];
            for (var i = 0; i < lines.Length; i++) page.AddText(lines[i], 13, new(56, 710 - (i * 24)), normal);
        }

        return pdf.Build();
    }

    private static void AddVault(List<object> records, DateOnly today)
    {
        var count = 0;
        var folders = ((string, string?, int)[])[("Personal", null, 5), ("Work", null, 5), ("Meetings", "Work", 2), ("Projects", null, 5), ("Learning", null, 5), ("Travel", null, 3), ("Reference", null, 8)];
        var ids = new Dictionary<string, Guid>();
        foreach (var (name, parent, notes) in folders)
        {
            var folder = Add(records, id => new VaultFolder(id, name) { ParentId = parent is null ? null : ids[parent] });
            ids[name] = folder.Id;
            if (count == 0)
            {
                var guide = NewDocument("Sample guide", folder.Id, 1, GuideText, true, ["guide", "sample"]);
                var packing = NewDocument("Sample packing list", folder.Id, 2, "- Sample item\n- Another sample item", false, ["sample"]);
                Add(records, id => new DocumentLink(id, guide.Id, packing.Id));
                var tickets = Add(records, id => new Attachment(id, guide.Id, "Sample tickets.pdf", 0));
                Add(records, id => new PdfMark(id, tickets.Id, 1) { Note = "A made-up note about the whole page." });
                Add(records, id => new Attachment(id, guide.Id, "Sample confirmation.pdf", 0));
                Add(records, id => new Attachment(id, guide.Id, "Sample budget.xlsx", 65_536));
                count++;
            }

            for (var i = 1; i <= notes; i++) NewNote($"Sample {name.ToLowerInvariant()} note {i}", folder.Id);
        }

        for (var i = 1; i <= 3; i++) NewNote($"Sample unsorted note {i}", null);

        void NewNote(string title, Guid? folder)
        {
            var n = count++;
            string[] tags = (n % 4) switch { 0 => ["idea"], 1 => ["reference", "sample"], _ => [] };
            NewDocument(title, folder, 1 + (n * 7 % 40), "A short made-up note.", n % 9 == 0, tags);
        }

        VaultDocument NewDocument(string title, Guid? folder, int daysAgo, string outline, bool favorite, string[] tags)
        {
            var edited = today.AddDays(-daysAgo).ToDateTime(new TimeOnly(18, 14));
            var document = Add(records, id => new VaultDocument(id, title)
            {
                FolderId = folder,
                IsFavorite = favorite,
                Tags = tags,
                Created = edited.AddDays(-4),
                Edited = edited,
                Text = outline.Replace("### ", "").Replace("## ", "").Replace("- ", ""),
            });
            records.Add(new DocumentBody(document.Id, Rtf.FromOutline(outline)));
            return document;
        }
    }

    private static void AddFinance(List<object> records, DateOnly today)
    {
        var start = DateTimeOffset.UnixEpoch.AddYears(51);
        var ids = Enumerable.Range(0, 5).Select(i => Guid.CreateVersion7(start.AddMilliseconds(i))).ToList();
        var (checking, savings, investments, card, loan) = (ids[0], ids[1], ids[2], ids[3], ids[4]);
        var transactions = Transactions(today, checking, savings, card, loan);

        // The opening balances are whatever makes today's balances come out at these round numbers.
        void NewAccount(Guid id, string name, AccountKind kind, decimal balance, decimal? rate = null, decimal? borrowed = null)
        {
            var account = new Account(id, name, kind) { Rate = rate, Borrowed = borrowed };
            var moved = new FinanceSnapshot { Transactions = transactions }.BalanceOf(account);
            records.Add(account with { Opening = balance - moved });
        }

        NewAccount(checking, "Sample checking", AccountKind.Checking, 1_250m);
        NewAccount(savings, "Sample savings", AccountKind.Savings, 8_000m);
        NewAccount(investments, "Sample investments", AccountKind.Investment, 0m);
        NewAccount(card, "Sample credit card", AccountKind.CreditCard, -430m, 19.9m);
        NewAccount(loan, "Sample loan", AccountKind.Loan, -3_200m, 5.5m, 8_000m);
        records.AddRange(transactions);
        AddStatementCheck(records, today, checking, transactions);

        var budgets = ((string, decimal)[])[("Housing", 1_200m), ("Groceries", 420m), ("Transport", 150m), ("Dining", 100m), ("Subscriptions", 50m)];
        foreach (var (category, limit) in budgets)
        {
            Add(records, id => new Budget(id, category, limit));
        }

        Add(records, id => new Bill(id, "Sample internet bill", 60m, today.AddDays(1), checking) { Category = "Subscriptions", Repeat = Repeat.Monthly });
        Add(records, id => new Bill(id, "Sample card payment", 120m, today.AddDays(4), checking) { ToAccountId = card, Repeat = Repeat.Monthly });
        Add(records, id => new Bill(id, "Sample insurance", 90m, today.AddDays(12), checking) { Category = "Insurance", Repeat = Repeat.Yearly });
        var goal = Add(records, id => new SavingsGoal(id, "Sample goal", 1_000m, 2_000m) { Share = 5 });
        Add(records, id => new SavingsGoal(id, "Sample emergency fund", 3_000m, 5_000m));
        Add(records, id => new SetAside(id, goal.Id, today.AddDays(-34), 200m));
        Add(records, id => new SetAside(id, goal.Id, today.AddDays(-9), 100m));

        var pay = Add(records, id => new Paycheck(id, "Sample employer", 1_800m, today.AddDays(6), checking)
        {
            Repeat = PayRepeat.EveryTwoWeeks, TaxRate = 18, SavingsRate = 5, OtherDeductions = 80,
        });
        foreach (var t in transactions.Where(t => t.Kind == TransactionKind.Income).OrderByDescending(t => t.Date).Take(3).Reverse())
        {
            Add(records, id => new Payday(id, pay.Id, t.Id, pay.Estimate));
        }

        AddHolding("Sample fund A", (300, 25m, 172m), (120, 15m, 186m), (0, 0m, 200m));
        AddHolding("Sample fund B", (240, 50m, 104m), (90, 25m, 97m), (0, 0m, 100m));

        // Each step is days ago, units bought, and the price that day.
        void AddHolding(string name, params (int Ago, decimal Units, decimal Price)[] steps)
        {
            var holding = Add(records, id => new Holding(id, investments, name, steps.Sum(s => s.Units), steps[^1].Price));
            foreach (var (ago, units, price) in steps)
            {
                Add(records, id => new HoldingPrice(id, holding.Id, today.AddDays(-ago), price));
                if (units > 0) Add(records, id => new HoldingTrade(id, holding.Id, today.AddDays(-ago), units, price));
            }
        }

        records.AddRange(Enumerable.Range(0, 30)
            .Select(i => new DatedAmount(today.AddDays(i - 29), 15_500m - ((29 - i) * 22) - ((29 - i) * 37 % 90))));
    }

    /// <summary>Last month's statement of the sample checking account, which matched.</summary>
    private static void AddStatementCheck(List<object> records, DateOnly today, Guid accountId, List<Transaction> transactions)
    {
        var account = records.OfType<Account>().First(a => a.Id == accountId);
        var date = new DateOnly(today.Year, today.Month, 1).AddDays(-1);
        var seen = transactions.Where(t => t.Date <= date && (t.AccountId == accountId || t.ToAccountId == accountId)).ToList();
        var balance = account.Opening + seen.Sum(t => FinanceSnapshot.EffectOn(account, t));
        Add(records, id => new StatementCheck(id, accountId, date, balance) { Transactions = seen.Select(t => t.Id).ToList() });
    }

    private static List<Transaction> Transactions(DateOnly today, Guid checking, Guid savings, Guid card, Guid loan)
    {
        var list = new List<Transaction>();
        var current = new DateOnly(today.Year, today.Month, 1);
        for (var ago = 0; ago < 6; ago++)
        {
            var month = current.AddMonths(-ago);
            void Add(int day, string payee, string category, Guid account, TransactionKind kind, decimal amount, Guid? to = null)
            {
                var date = month.AddDays(day - 1);
                if (date > today) return;
                list.Add(new(Guid.CreateVersion7(), date, payee, kind, amount, account) { Category = category, ToAccountId = to });
            }

            Add(1, "Sample employer", "Salary", checking, TransactionKind.Income, 1_300m + (ago * 53 % 200));
            Add(15, "Sample employer", "Salary", checking, TransactionKind.Income, 1_300m);
            Add(2, "Sample landlord", "Housing", checking, TransactionKind.Expense, 1_100m);
            Add(5, "Move to savings", "", checking, TransactionKind.Transfer, 300m, savings);
            Add(10, "Sample loan payment", "", checking, TransactionKind.Transfer, 150m, loan);
            Add(8, "Sample streaming", "Subscriptions", card, TransactionKind.Expense, 36m);
            Add(12, "Sample pharmacy", "Health", card, TransactionKind.Expense, 45m);
            Add(9, "Sample superstore", "", card, TransactionKind.Expense, 64m);
            if (list[^1].Payee == "Sample superstore") list[^1] = list[^1] with { Splits = [new("Groceries", 40m), new("Household", 24m)] };
            Add(20, "Sample gift shop", "Gifts", card, TransactionKind.Expense, 30m + (ago * 41 % 170));
            for (var week = 0; week < 4; week++)
            {
                Add(3 + (week * 7), "Sample grocery store", "Groceries", card, TransactionKind.Expense, 78m + ((week + ago) * 13 % 40));
                Add(6 + (week * 7), "Sample cafe", "Dining", card, TransactionKind.Expense, 24m + ((week + ago) * 7 % 15));
                Add(4 + (week * 7), "Sample transit", "Transport", card, TransactionKind.Expense, 28m);
            }
        }

        return list;
    }
}
