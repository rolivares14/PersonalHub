namespace PersonalHub.Core.Vault;

public sealed record VaultFolder(Guid Id, string Name) : IRecord;

/// <summary>FolderId is null while a document is in the inbox. Text is the plain wording, used for search.</summary>
public sealed record VaultDocument(Guid Id, string Title) : IRecord
{
    public Guid? FolderId { get; init; }
    public bool IsFavorite { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public DateTime Created { get; init; }
    public DateTime Edited { get; init; }
    public string Text { get; init; } = "";

    public string TagText => string.Join(", ", Tags);
    public int Words => Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>Turns "work, ideas, Work" into separate tags without blanks or repeats.</summary>
    public static IReadOnlyList<string> ParseTags(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}

/// <summary>The formatted text, kept apart so that listing documents stays quick. Id is the document's ID.</summary>
public sealed record DocumentBody(Guid Id, string Rtf) : IRecord;

/// <summary>A file copied into the app's own folder.</summary>
public sealed record Attachment(Guid Id, Guid DocumentId, string Name, long Bytes) : IRecord
{
    public bool IsPdf => Path.GetExtension(Name).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    public string StoredName => Id.ToString("N") + Path.GetExtension(Name);

    public string Size => Bytes switch
    {
        < 1024 => $"{Bytes} bytes",
        < 1024 * 1024 => $"{Bytes / 1024.0:0} KB",
        _ => $"{Bytes / (1024.0 * 1024):0.0} MB",
    };

    public override string ToString() => Name;
}

/// <summary>The wording found in an attached file. Id is the attachment's ID.</summary>
public sealed record AttachmentText(Guid Id, string Text) : IRecord;

/// <summary>An attached file with everything in it that can be searched, including notes made on it.</summary>
public sealed record AttachedText(Attachment File, string Text)
{
    public bool Matches(string query) =>
        File.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || Text.Contains(query, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Two documents that belong together. It does not matter which one was linked first.</summary>
public sealed record DocumentLink(Guid Id, Guid FromId, Guid ToId) : IRecord;

/// <summary>A link as seen from one of its documents.</summary>
public sealed record LinkedDocument(DocumentLink Link, VaultDocument Document)
{
    public string Title => Document.Title;

    public override string ToString() => Title;
}

public enum LibraryView { All, Favorites, Recent, Inbox, Folder, Tag }

public sealed record LibraryFilter(LibraryView View, Guid? FolderId = null, string? Tag = null);

public sealed record LibraryEntry(string Title, string Glyph, int Count, LibraryFilter Filter)
{
    public override string ToString() => Title;
}

public sealed class LibraryGroup(string name, IEnumerable<LibraryEntry> entries) : List<LibraryEntry>(entries)
{
    public string Name { get; } = name;
}

/// <summary>Everything the Knowledge Vault page shows, apart from the formatted text.</summary>
public sealed record VaultSnapshot
{
    public const int RecentDays = 7;

    public static VaultSnapshot Empty { get; } = new();

    public IReadOnlyList<VaultDocument> Documents { get; init; } = [];
    public IReadOnlyList<VaultFolder> Folders { get; init; } = [];

    public string FolderName(Guid? id) => Folders.FirstOrDefault(f => f.Id == id)?.Name ?? "Inbox";

    /// <summary>The library list: fixed views first, then folders and tags by name.</summary>
    public IReadOnlyList<LibraryGroup> Library(DateOnly today)
    {
        LibraryEntry Entry(string title, string glyph, LibraryFilter filter) =>
            new(title, glyph, Find(filter, "", today).Count, filter);

        var byName = StringComparer.CurrentCultureIgnoreCase;
        List<LibraryGroup> groups =
        [
            new("Documents",
            [
                Entry("All documents", "\uE8A5", new(LibraryView.All)),
                Entry("Favorites", "\uE734", new(LibraryView.Favorites)),
                Entry("Recent", "\uE823", new(LibraryView.Recent)),
                Entry("Inbox", "\uE896", new(LibraryView.Inbox)),
            ]),
            new("Folders", Folders.OrderBy(f => f.Name, byName)
                .Select(f => Entry(f.Name, "\uE8B7", new(LibraryView.Folder, FolderId: f.Id)))),
            new("Tags", Documents.SelectMany(d => d.Tags).Distinct(byName).Order(byName)
                .Select(t => Entry(t, "\uE8EC", new(LibraryView.Tag, Tag: t)))),
        ];
        return groups.Where(g => g.Count > 0).ToList();
    }

    /// <summary>Documents in a view whose title, tags, text, or attached files contain the words, most recently edited first.</summary>
    public IReadOnlyList<VaultDocument> Find(LibraryFilter filter, string? text, DateOnly today, IEnumerable<AttachedText>? files = null)
    {
        var query = text?.Trim() ?? "";
        bool Matches(string value) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        var inFiles = query.Length == 0 ? [] : (files ?? []).Where(f => f.Matches(query)).Select(f => f.File.DocumentId).ToHashSet();
        return Documents
            .Where(d => IsIn(d, filter, today))
            .Where(d => Matches(d.Title) || d.Tags.Any(Matches) || Matches(d.Text) || inFiles.Contains(d.Id))
            .OrderByDescending(d => d.Edited)
            .ToList();
    }

    private static bool IsIn(VaultDocument d, LibraryFilter filter, DateOnly today) => filter.View switch
    {
        LibraryView.Favorites => d.IsFavorite,
        LibraryView.Recent => DateOnly.FromDateTime(d.Edited) > today.AddDays(-RecentDays),
        LibraryView.Inbox => d.FolderId is null,
        LibraryView.Folder => d.FolderId == filter.FolderId,
        LibraryView.Tag => d.Tags.Contains(filter.Tag!, StringComparer.CurrentCultureIgnoreCase),
        _ => true,
    };
}
