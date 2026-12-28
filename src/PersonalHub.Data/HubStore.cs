using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PersonalHub.Core;
using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Fitness;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;
using PersonalHub.Core.Vault;

namespace PersonalHub.Data;

/// <summary>Reads and saves everything in the app. Each call opens the database, does one complete change, and closes it.</summary>
public sealed class HubStore : IDisposable
{
    private readonly DbContextOptions<HubDb> _options;
    private readonly SqliteConnection? _memory;
    private readonly string _files;
    private readonly Lock _reading = new();
    private readonly Lock _textLock = new();
    private IReadOnlyList<AttachedText>? _fileTexts;

    private HubStore(DbContextOptions<HubDb> options, string files, SqliteConnection? memory)
    {
        _options = options;
        _files = files;
        _memory = memory;
        using var db = Open();

        // Only when needed, because an upgrade that is cut short leaves a lock behind.
        if (db.Database.GetPendingMigrations().Any())
        {
            db.Database.Migrate();
        }
    }

    public bool IsSample => _memory is not null;

    /// <summary>Opens the database in this folder, creating or upgrading it when needed.</summary>
    public static HubStore OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "personalhub.db") };
        return new(new DbContextOptionsBuilder<HubDb>().UseSqlite(path.ToString()).Options, Path.Combine(folder, "files"), null);
    }

    /// <summary>Made-up records in memory. Changes work, but everything is gone once this is disposed.</summary>
    public static HubStore OpenSample(DateOnly today)
    {
        var memory = new SqliteConnection("Data Source=:memory:");
        memory.Open();
        var files = Path.Combine(Path.GetTempPath(), $"PersonalHub-sample-{Guid.NewGuid():N}");
        var store = new HubStore(new DbContextOptionsBuilder<HubDb>().UseSqlite(memory).Options, files, memory);
        using var db = store.Open();
        db.AddRange(SampleData.Records(today));
        db.SaveChanges();
        store.AddSampleFiles();
        return store;
    }

    public ProjectsSnapshot Projects()
    {
        using var db = Open();
        return new()
        {
            Projects = All<Project>(db),
            Milestones = All<Milestone>(db),
            Tasks = All<ProjectTask>(db),
            Journal = All<JournalEntry>(db).OrderByDescending(j => j.Date).ToList(),
        };
    }

    public IReadOnlyList<Reminder> Reminders()
    {
        using var db = Open();
        return All<Reminder>(db);
    }

    public FitnessSnapshot Fitness()
    {
        using var db = Open();
        return new()
        {
            Days = db.Set<FitnessDay>().AsNoTracking().OrderBy(d => d.Date).ToList(),
            Plan = db.Set<FitnessPlan>().AsNoTracking().FirstOrDefault() ?? FitnessPlan.Default,
        };
    }

    public VaultSnapshot Vault()
    {
        using var db = Open();
        return new() { Documents = All<VaultDocument>(db), Folders = All<VaultFolder>(db) };
    }

    public FinanceSnapshot Finance()
    {
        using var db = Open();
        return FinanceFrom(db);
    }

    public DashboardSnapshot Dashboard(DateOnly today)
    {
        using var db = Open();
        return DashboardSnapshot.From(Projects(), FinanceFrom(db), All<Reminder>(db), db.Set<VaultDocument>().Count(), today);
    }

    public string BodyOf(VaultDocument document)
    {
        using var db = Open();
        return db.Find<DocumentBody>(document.Id)?.Rtf ?? "";
    }

    public IReadOnlyList<Attachment> AttachmentsOf(VaultDocument document)
    {
        using var db = Open();
        return db.Set<Attachment>().AsNoTracking().Where(a => a.DocumentId == document.Id).AsEnumerable().OrderBy(a => a.Id).ToList();
    }

    /// <summary>The highlights and notes on a PDF, in page order.</summary>
    public IReadOnlyList<PdfMark> MarksOf(Attachment attachment)
    {
        using var db = Open();
        return db.Set<PdfMark>().AsNoTracking().Where(m => m.AttachmentId == attachment.Id).AsEnumerable()
            .OrderBy(m => m.Page).ThenBy(m => m.Boxes.Count == 0 ? 0 : m.Boxes[0].Y).ThenBy(m => m.Id).ToList();
    }

    public IReadOnlyList<LinkedDocument> LinksOf(VaultDocument document)
    {
        using var db = Open();
        return db.Set<DocumentLink>().AsNoTracking().Where(l => l.FromId == document.Id || l.ToId == document.Id).ToList()
            .Select(l => new LinkedDocument(l, db.Find<VaultDocument>(l.FromId == document.Id ? l.ToId : l.FromId)!))
            .OrderBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Every attached file with its wording and notes. Kept until one of them changes.</summary>
    public IReadOnlyList<AttachedText> FileTexts()
    {
        lock (_textLock)
        {
            if (_fileTexts is not null) return _fileTexts;
            using var db = Open();
            var texts = db.Set<AttachmentText>().AsNoTracking().ToDictionary(t => t.Id, t => t.Text);
            var marks = All<PdfMark>(db).ToLookup(m => m.AttachmentId);
            return _fileTexts = All<Attachment>(db)
                .Select(a => new AttachedText(a, string.Join('\n', marks[a.Id].Select(m => m.Note).Append(texts.GetValueOrDefault(a.Id, "")).Where(t => t.Length > 0))))
                .ToList();
        }
    }

    /// <summary>Reads files that have not been read yet, so that they can be searched. Large ones take a while.</summary>
    public void ReadNewFiles()
    {
        lock (_reading)
        {
            List<Attachment> unread;
            using (var db = Open())
            {
                unread = db.Set<Attachment>().AsNoTracking().Where(a => !db.Set<AttachmentText>().Any(t => t.Id == a.Id)).ToList();
            }

            foreach (var file in unread.Where(a => File.Exists(FileOf(a))))
            {
                try
                {
                    Save(new AttachmentText(file.Id, FileText.Read(FileOf(file))));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbUpdateException)
                {
                    // It was removed meanwhile or is in use. If it is still there, it is read next time.
                }
            }
        }
    }

    /// <summary>Adds the records, or replaces the ones already saved under the same IDs. All of them are saved or none.</summary>
    public void Save(params IRecord[] records)
    {
        using var db = Open();
        foreach (var record in records)
        {
            Put(db, record);
        }

        Commit(db);
    }

    public void Delete(IRecord record)
    {
        using var db = Open();
        List<string> files = record switch
        {
            VaultDocument d => AttachmentsOf(d).Select(FileOf).ToList(),
            Attachment a => [FileOf(a)],
            _ => [],
        };
        if (db.Find(record.GetType(), record.Id) is not { } saved)
        {
            return;
        }

        switch (record)
        {
            case HoldingTrade trade:
                ChangeUnits(db, trade.HoldingId, -trade.Change);
                if (trade.TransactionId is { } id && db.Find<Transaction>(id) is { } payment) db.Remove(payment);
                break;
            case HoldingPrice price:
                db.Remove(saved);
                UseLatestPrice(db, price.HoldingId);
                break;
        }

        // What was inside a folder moves up to the folder around it.
        if (saved is VaultFolder folder)
        {
            foreach (var d in db.Set<VaultDocument>().AsNoTracking().Where(d => d.FolderId == folder.Id).ToList()) Put(db, d with { FolderId = folder.ParentId });
            foreach (var f in db.Set<VaultFolder>().AsNoTracking().Where(f => f.ParentId == folder.Id).ToList()) Put(db, f with { ParentId = folder.ParentId });
        }

        if (record is ProjectTask task)
        {
            foreach (var other in All<ProjectTask>(db).Where(t => t.DependsOn.Contains(task.Id)))
            {
                Put(db, other with { DependsOn = other.DependsOn.Where(id => id != task.Id).ToList() });
            }
        }

        db.Remove(saved);
        Commit(db);
        if (Directory.Exists(_files)) files.ForEach(File.Delete);
    }

    /// <summary>Records the payment and moves the bill to its next date, or removes it when it does not repeat.</summary>
    public void PayBill(Bill bill, Transaction payment)
    {
        using var db = Open();
        db.Add(payment);
        if (bill.Next() is { } next)
        {
            Put(db, next);
        }
        else if (db.Find<Bill>(bill.Id) is { } saved)
        {
            db.Remove(saved);
        }

        Commit(db);
    }

    /// <summary>
    /// Records a purchase or sale and changes the units owned to match. Payment is the transfer that goes with it.
    /// Without one, a transfer recorded earlier for the same trade is removed.
    /// </summary>
    public void SaveTrade(HoldingTrade trade, Transaction? payment)
    {
        using var db = Open();
        var before = db.Set<HoldingTrade>().AsNoTracking().FirstOrDefault(t => t.Id == trade.Id);
        if (payment is not null) Put(db, payment);
        Put(db, trade with { TransactionId = payment?.Id });
        if (before?.TransactionId is { } old && old != payment?.Id && db.Find<Transaction>(old) is { } unwanted) db.Remove(unwanted);
        ChangeUnits(db, trade.HoldingId, trade.Change - (before?.Change ?? 0));

        // Correcting a trade also corrects the price that was noted from it.
        var noted = before is null ? null : db.Set<HoldingPrice>().FirstOrDefault(p => p.HoldingId == before.HoldingId && p.Date == before.Date);
        AddPrice(db, trade.HoldingId, trade.Date, trade.Price, noted?.Price == before?.Price ? noted : null, replace: false);
        Commit(db);
    }

    /// <summary>
    /// Records what one unit was worth on a day. The latest day decides the price of the holding.
    /// Corrected is the entry that this one takes the place of.
    /// </summary>
    public void SavePrice(Holding holding, DateOnly date, decimal price, HoldingPrice? corrected = null)
    {
        using var db = Open();
        AddPrice(db, holding.Id, date, price, corrected is null ? null : db.Find<HoldingPrice>(corrected.Id), replace: true);
        Commit(db);
    }

    /// <summary>Copies the file into the app's folder, so the original can be moved or deleted.</summary>
    public Attachment Attach(VaultDocument document, string path)
    {
        var attachment = new Attachment(Guid.CreateVersion7(), document.Id, Path.GetFileName(path), new FileInfo(path).Length);
        Directory.CreateDirectory(_files);
        try
        {
            File.Copy(path, FileOf(attachment));
            Save(attachment);
        }
        catch
        {
            File.Delete(FileOf(attachment));
            throw;
        }

        return attachment;
    }

    public string FileOf(Attachment attachment) => Path.Combine(_files, attachment.StoredName);

    public void Dispose()
    {
        if (_memory is null) return;
        _memory.Dispose();
        if (Directory.Exists(_files)) Directory.Delete(_files, recursive: true);
    }

    /// <summary>The sample PDFs are real files, so that they can be opened, highlighted, and searched.</summary>
    private void AddSampleFiles()
    {
        List<Attachment> attachments;
        using (var db = Open())
        {
            attachments = All<Attachment>(db);
        }

        Directory.CreateDirectory(_files);
        foreach (var attachment in attachments.Where(a => a.IsPdf))
        {
            var content = SampleData.Pdf(Path.GetFileNameWithoutExtension(attachment.Name));
            File.WriteAllBytes(FileOf(attachment), content);
            Save(attachment with { Bytes = content.Length });
        }

        ReadNewFiles();
    }

    private static List<T> All<T>(HubDb db)
        where T : class, IRecord =>
        db.Set<T>().AsNoTracking().AsEnumerable().OrderBy(r => r.Id).ToList();

    private static FinanceSnapshot FinanceFrom(HubDb db) => new()
    {
        Accounts = All<Account>(db),
        Transactions = All<Transaction>(db),
        Budgets = All<Budget>(db),
        Bills = All<Bill>(db),
        Goals = All<SavingsGoal>(db),
        Holdings = All<Holding>(db),
        Paychecks = All<Paycheck>(db),
        Paydays = All<Payday>(db),
        SetAsides = All<SetAside>(db),
        Checks = All<StatementCheck>(db),
        Trades = All<HoldingTrade>(db),
        Prices = All<HoldingPrice>(db).OrderBy(p => p.Date).ToList(),
        InvestmentHistory = db.Set<DatedAmount>().AsNoTracking().OrderBy(d => d.Date).ToList(),
    };

    private static void ChangeUnits(HubDb db, Guid holdingId, decimal change)
    {
        var holding = db.Find<Holding>(holdingId)!;
        db.Entry(holding).CurrentValues.SetValues(holding with { Units = holding.Units + change });
    }

    private static void AddPrice(HubDb db, Guid holdingId, DateOnly date, decimal price, HoldingPrice? corrected, bool replace)
    {
        var known = db.Set<HoldingPrice>().Where(p => p.HoldingId == holdingId).ToList();
        var today = DateOnly.FromDateTime(DateTime.Now);

        // The price a holding was added with has no date. It counts as today's, so that an older one does not replace it.
        if (known.Count == 0 && date < today) db.Add(new HoldingPrice(Guid.CreateVersion7(), holdingId, today, db.Find<Holding>(holdingId)!.Price));
        var same = known.FirstOrDefault(p => p.Date == date);
        if (corrected is not null && corrected != same) db.Remove(corrected);
        if (same is null) db.Add(new HoldingPrice(Guid.CreateVersion7(), holdingId, date, price));
        else if (replace || same == corrected) db.Entry(same).CurrentValues.SetValues(same with { Price = price });
        UseLatestPrice(db, holdingId);
    }

    private static void UseLatestPrice(HubDb db, Guid holdingId)
    {
        db.Set<HoldingPrice>().Where(p => p.HoldingId == holdingId).Load();
        var latest = db.ChangeTracker.Entries<HoldingPrice>()
            .Where(e => e.State != EntityState.Deleted && e.Entity.HoldingId == holdingId)
            .MaxBy(e => e.Entity.Date)?.Entity;
        var holding = db.Find<Holding>(holdingId)!;
        if (latest is not null) db.Entry(holding).CurrentValues.SetValues(holding with { Price = latest.Price });
    }

    private static void Put(HubDb db, IRecord record)
    {
        if (db.Find(record.GetType(), record.Id) is { } saved)
        {
            db.Entry(saved).CurrentValues.SetValues(record);
        }
        else
        {
            db.Add(record);
        }
    }

    /// <summary>Saves the change and, when it could affect investments, notes what they are worth today.</summary>
    private void Commit(HubDb db)
    {
        var affectsFiles = db.ChangeTracker.Entries().Any(e =>
            e.Entity is Attachment or AttachmentText or PdfMark || e is { Entity: VaultDocument, State: EntityState.Deleted });
        var affectsInvestments = db.ChangeTracker.Entries().Any(e => e.Entity is Account or Holding or Transaction);
        using var change = db.Database.BeginTransaction();
        db.SaveChanges();
        if (affectsInvestments)
        {
            NoteInvestments(db);
        }

        change.Commit();
        if (affectsFiles)
        {
            lock (_textLock) _fileTexts = null;
        }
    }

    private static void NoteInvestments(HubDb db)
    {
        var finance = FinanceFrom(db);
        var today = new DatedAmount(DateOnly.FromDateTime(DateTime.Now), finance.InvestmentValue);
        var last = finance.InvestmentHistory.LastOrDefault()?.Amount ?? 0;
        if (last == today.Amount)
        {
            return;
        }

        if (db.Find<DatedAmount>(today.Date) is { } saved)
        {
            db.Entry(saved).CurrentValues.SetValues(today);
        }
        else
        {
            db.Add(today);
        }

        db.SaveChanges();
    }

    private HubDb Open() => new(_options);
}
