using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PersonalHub.Core;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Fitness;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;
using PersonalHub.Core.Vault;

namespace PersonalHub.Data;

/// <summary>
/// The database layout. After changing it, run:
/// dotnet ef migrations add NameOfChange --project src/PersonalHub.Data
/// </summary>
internal sealed class HubDb(DbContextOptions<HubDb> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder conventions)
    {
        conventions.Properties<Enum>().HaveConversion<string>();
        conventions.Properties<IReadOnlyList<string>>().HaveConversion<ListConverter<string>, ListComparer<string>>();
        conventions.Properties<IReadOnlyList<PdfBox>>().HaveConversion<ListConverter<PdfBox>, ListComparer<PdfBox>>();
        conventions.Properties<IReadOnlyList<CategoryPart>>().HaveConversion<ListConverter<CategoryPart>, ListComparer<CategoryPart>>();
        conventions.Properties<IReadOnlyList<Guid>>().HaveConversion<ListConverter<Guid>, ListComparer<Guid>>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        Table<Project>(model, "Projects");
        var milestones = Table<Milestone>(model, "Milestones");
        BelongsTo<Milestone, Project>(milestones, nameof(Milestone.ProjectId), DeleteBehavior.Cascade);
        var tasks = Table<ProjectTask>(model, "Tasks");
        BelongsTo<ProjectTask, Project>(tasks, nameof(ProjectTask.ProjectId), DeleteBehavior.Cascade);
        BelongsTo<ProjectTask, Milestone>(tasks, nameof(ProjectTask.MilestoneId), DeleteBehavior.SetNull);
        var journal = Table<JournalEntry>(model, "Journal");
        BelongsTo<JournalEntry, Project>(journal, nameof(JournalEntry.ProjectId), DeleteBehavior.SetNull);

        var folders = Table<VaultFolder>(model, "Folders");
        BelongsTo<VaultFolder, VaultFolder>(folders, nameof(VaultFolder.ParentId), DeleteBehavior.SetNull);
        var documents = Table<VaultDocument>(model, "Documents");
        BelongsTo<VaultDocument, VaultFolder>(documents, nameof(VaultDocument.FolderId), DeleteBehavior.SetNull);
        Table<DocumentBody>(model, "DocumentBodies")
            .HasOne<VaultDocument>().WithOne().HasForeignKey<DocumentBody>(b => b.Id).OnDelete(DeleteBehavior.Cascade);
        var attachments = Table<Attachment>(model, "Attachments");
        BelongsTo<Attachment, VaultDocument>(attachments, nameof(Attachment.DocumentId), DeleteBehavior.Cascade);
        Table<AttachmentText>(model, "AttachmentTexts")
            .HasOne<Attachment>().WithOne().HasForeignKey<AttachmentText>(t => t.Id).OnDelete(DeleteBehavior.Cascade);
        var marks = Table<PdfMark>(model, "PdfMarks");
        BelongsTo<PdfMark, Attachment>(marks, nameof(PdfMark.AttachmentId), DeleteBehavior.Cascade);
        var links = Table<DocumentLink>(model, "DocumentLinks");
        BelongsTo<DocumentLink, VaultDocument>(links, nameof(DocumentLink.FromId), DeleteBehavior.Cascade);
        BelongsTo<DocumentLink, VaultDocument>(links, nameof(DocumentLink.ToId), DeleteBehavior.Cascade);

        Table<Account>(model, "Accounts");
        Table<Budget>(model, "Budgets");
        Table<SavingsGoal>(model, "SavingsGoals");
        var transactions = Table<Transaction>(model, "Transactions");
        transactions.Ignore(t => t.Parts);
        BelongsTo<Transaction, Account>(transactions, nameof(Transaction.AccountId), DeleteBehavior.Restrict);
        BelongsTo<Transaction, Account>(transactions, nameof(Transaction.ToAccountId), DeleteBehavior.Restrict);
        var bills = Table<Bill>(model, "Bills");
        BelongsTo<Bill, Account>(bills, nameof(Bill.AccountId), DeleteBehavior.Restrict);
        BelongsTo<Bill, Account>(bills, nameof(Bill.ToAccountId), DeleteBehavior.Restrict);
        var holdings = Table<Holding>(model, "Holdings");
        BelongsTo<Holding, Account>(holdings, nameof(Holding.AccountId), DeleteBehavior.Restrict);
        var paychecks = Table<Paycheck>(model, "Paychecks");
        BelongsTo<Paycheck, Account>(paychecks, nameof(Paycheck.AccountId), DeleteBehavior.Restrict);
        var paydays = Table<Payday>(model, "Paydays");
        BelongsTo<Payday, Paycheck>(paydays, nameof(Payday.PaycheckId), DeleteBehavior.Cascade);
        BelongsTo<Payday, Transaction>(paydays, nameof(Payday.TransactionId), DeleteBehavior.Cascade);
        var setAsides = Table<SetAside>(model, "SetAsides");
        BelongsTo<SetAside, SavingsGoal>(setAsides, nameof(SetAside.GoalId), DeleteBehavior.Cascade);
        BelongsTo<SetAside, Transaction>(setAsides, nameof(SetAside.TransactionId), DeleteBehavior.Cascade);
        var checks = Table<StatementCheck>(model, "StatementChecks");
        BelongsTo<StatementCheck, Account>(checks, nameof(StatementCheck.AccountId), DeleteBehavior.Cascade);
        var trades = Table<HoldingTrade>(model, "HoldingTrades");
        BelongsTo<HoldingTrade, Holding>(trades, nameof(HoldingTrade.HoldingId), DeleteBehavior.Cascade);
        BelongsTo<HoldingTrade, Transaction>(trades, nameof(HoldingTrade.TransactionId), DeleteBehavior.SetNull);
        var prices = Table<HoldingPrice>(model, "HoldingPrices");
        BelongsTo<HoldingPrice, Holding>(prices, nameof(HoldingPrice.HoldingId), DeleteBehavior.Cascade);
        prices.HasIndex(p => new { p.HoldingId, p.Date }).IsUnique();
        Table<Reminder>(model, "Reminders");
        Table<FitnessDay>(model, "FitnessDays").HasIndex(d => d.Date).IsUnique();
        Table<FitnessPlan>(model, "FitnessPlan");
        model.Entity<DatedAmount>().ToTable("InvestmentHistory").HasKey(d => d.Date);
    }

    private static EntityTypeBuilder<T> Table<T>(ModelBuilder model, string name)
        where T : class, IRecord
    {
        var entity = model.Entity<T>().ToTable(name);
        entity.HasKey(r => r.Id);
        entity.Property(r => r.Id).ValueGeneratedNever();
        return entity;
    }

    private static void BelongsTo<T, TParent>(EntityTypeBuilder<T> entity, string key, DeleteBehavior onDelete)
        where T : class
        where TParent : class =>
        entity.HasOne<TParent>().WithMany().HasForeignKey(key).OnDelete(onDelete);

    private sealed class ListConverter<T>() : ValueConverter<IReadOnlyList<T>, string>(
        list => JsonSerializer.Serialize(list, JsonSerializerOptions.Default),
        text => JsonSerializer.Deserialize<List<T>>(text, JsonSerializerOptions.Default)!);

    private sealed class ListComparer<T>() : ValueComparer<IReadOnlyList<T>>(
        (a, b) => a!.SequenceEqual(b!), list => list.Count, list => list);
}

/// <summary>Lets the dotnet ef tool create migrations. The app never uses it.</summary>
internal sealed class MigrationToolFactory : IDesignTimeDbContextFactory<HubDb>
{
    public HubDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HubDb>().UseSqlite("Data Source=design-time.db").Options);
}
