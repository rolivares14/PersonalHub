using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;
using PersonalHub.Core.Vault;

namespace PersonalHub.Core.Search;

/// <summary>One match. Glyph is a Segoe Fluent Icons character.</summary>
public sealed record SearchResult(IRecord Record, string Group, string Title, string Detail, string Glyph)
{
    public override string ToString() => Title;
}

public sealed class SearchGroup(string name, IEnumerable<SearchResult> results) : List<SearchResult>(results)
{
    public string Name { get; } = name;
    public string Heading => $"{Name} ({Count})";
}

/// <summary>Finds records by the words in them, using the records as they were when this was created.</summary>
public sealed class RecordSearch
{
    private const int SnippetLength = 100;

    private readonly List<Entry> _entries = [];

    public RecordSearch(ProjectsSnapshot projects, VaultSnapshot vault, FinanceSnapshot finance, IReadOnlyList<Reminder> reminders, IReadOnlyList<AttachedText>? files = null)
    {
        foreach (var d in vault.Documents.OrderByDescending(d => d.Edited))
        {
            Add(d, "Documents", d.Title, vault.FolderName(d.FolderId), "\uE8A5", d.Text, d.TagText);
        }

        var titles = vault.Documents.ToDictionary(d => d.Id, d => d.Title);
        foreach (var f in files ?? []) Add(f.File, "Files", f.File.Name, $"In {titles.GetValueOrDefault(f.File.DocumentId, "a document")}", "\uE723", f.Text);

        foreach (var p in projects.Projects) Add(p, "Projects", p.Name, ProjectBoard.StatusName(p.Status), "\uE9D5", p.Description, string.Join(", ", p.Tags));
        foreach (var t in projects.Tasks) Add(t, "Tasks", t.Title, projects.ProjectName(t.ProjectId), "\uE73E");
        foreach (var m in projects.Milestones) Add(m, "Milestones", m.Name, projects.ProjectName(m.ProjectId), "\uE7C1");
        foreach (var j in projects.Journal) Add(j, j.ProjectId is null ? "Journal" : "Project journals", j.Title, Join($"{j.Date:MMM d, yyyy}", projects.ProjectName(j.ProjectId)), "\uE70F", j.Text);

        foreach (var r in reminders) Add(r, "Reminders", r.Title, Join($"{r.Date:MMM d, yyyy}", r.IsDone ? "Finished" : ""), "\uE916", r.Note);

        foreach (var a in finance.Accounts) Add(a, "Accounts", a.Name, Account.KindName(a.Kind), "\uE825");
        foreach (var t in finance.FindTransactions(null, "", DateOnly.MinValue, DateOnly.MaxValue))
        {
            var amount = t.Transaction.Amount;
            Add(t.Transaction, "Transactions", t.Transaction.Payee, Join($"{t.Transaction.Date:MMM d, yyyy}", $"{amount:C2}", t.Category, t.Accounts), "\uE8C7", "", $"{amount:0.00}");
        }

        foreach (var b in finance.Bills.OrderBy(b => b.Due)) Add(b, "Bills", b.Name, Join($"Due {b.Due:MMM d, yyyy}", $"{b.Amount:C2}", b.Category), "\uE787");
        foreach (var p in finance.Paychecks) Add(p, "Paychecks", p.Name, $"Next {p.NextDate:MMM d, yyyy}, about {p.Estimate:C2}", "\uE8C7");
        foreach (var b in finance.Budgets) Add(b, "Budgets", b.Category, $"{b.Limit:C0} a month", "\uE9D9");
        foreach (var g in finance.Goals) Add(g, "Savings goals", g.Name, $"{finance.SavedFor(g):C0} of {g.Target:C0}", "\uE7C1");
        foreach (var h in finance.Holdings) Add(h, "Holdings", h.Name, finance.AccountName(h.AccountId), "\uE9D2");
    }

    /// <summary>Records that contain every word, in any order. Matches in the title come first within each group.</summary>
    public IReadOnlyList<SearchGroup> Find(string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        return _entries
            .Where(e => words.All(w => Has(e.Title, w) || Has(e.Detail, w) || Has(e.Text, w) || Has(e.Other, w)))
            .GroupBy(e => e.Group)
            .Select(g => new SearchGroup(g.Key, g
                .OrderByDescending(e => words.All(w => Has(e.Title, w)))
                .Select(e => new SearchResult(e.Record, e.Group, e.Title, Join(e.Detail, Snippet(e.Text, words)), e.Glyph))))
            .ToList();
    }

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static string Join(params string[] parts) => string.Join(" \u00B7 ", parts.Where(p => p.Length > 0));

    /// <summary>The part of the text around the first word found in it, on one line.</summary>
    private static string Snippet(string text, string[] words)
    {
        var at = words.Select(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
        if (at < 0) return "";
        var start = at < SnippetLength / 3 ? 0 : text.LastIndexOf(' ', at - (SnippetLength / 3)) + 1;
        var end = Math.Min(text.Length, start + SnippetLength);
        var part = string.Join(' ', text[start..end].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return (start > 0 ? "\u2026" : "") + part + (end < text.Length ? "\u2026" : "");
    }

    private void Add(IRecord record, string group, string title, string detail, string glyph, string text = "", string other = "") =>
        _entries.Add(new(record, group, title, detail, glyph, text, other));

    /// <summary>Text is searched and quoted in results. Other is only searched.</summary>
    private sealed record Entry(IRecord Record, string Group, string Title, string Detail, string Glyph, string Text, string Other);
}
