using PersonalHub.Core.Vault;

namespace PersonalHub.Tests.Unit;

public class VaultTests
{
    private static readonly DateOnly Today = new(2026, 3, 15);
    private static readonly VaultFolder Home = new(Guid.CreateVersion7(), "Home");
    private static readonly VaultFolder Bare = new(Guid.CreateVersion7(), "Bare");

    private static readonly VaultSnapshot Small = new()
    {
        Folders = [Home, Bare],
        Documents =
        [
            Doc("Old plan", Home, 30, "apples and pears") with { IsFavorite = true, Tags = ["Food"] },
            Doc("New plan", Home, 2, "nothing here"),
            Doc("Loose page", null, 7, "more APPLES") with { Tags = ["food", "todo"] },
        ],
    };

    private static VaultDocument Doc(string title, VaultFolder? folder, int daysAgo, string text) =>
        new(Guid.CreateVersion7(), title) { FolderId = folder?.Id, Edited = Today.AddDays(-daysAgo).ToDateTime(new(9, 0)), Text = text };

    private static IEnumerable<string> Titles(LibraryFilter filter, string text = "") =>
        Small.Find(filter, text, Today).Select(d => d.Title);

    [Fact]
    public void Views_select_the_right_documents_newest_first()
    {
        Assert.Equal(["New plan", "Loose page", "Old plan"], Titles(new(LibraryView.All)));
        Assert.Equal(["Old plan"], Titles(new(LibraryView.Favorites)));
        Assert.Equal(["New plan"], Titles(new(LibraryView.Recent)));
        Assert.Equal(["Loose page"], Titles(new(LibraryView.Inbox)));
        Assert.Equal(["New plan", "Old plan"], Titles(new(LibraryView.Folder, FolderId: Home.Id)));
        Assert.Equal(["Loose page", "Old plan"], Titles(new(LibraryView.Tag, Tag: "food")));
    }

    [Fact]
    public void Search_covers_title_tags_and_text_within_the_view()
    {
        Assert.Equal(["Loose page", "Old plan"], Titles(new(LibraryView.All), " apples "));
        Assert.Equal(["Loose page"], Titles(new(LibraryView.Inbox), "apples"));
        Assert.Equal(["Loose page"], Titles(new(LibraryView.All), "todo"));
        Assert.Empty(Titles(new(LibraryView.All), "zzz"));
    }

    [Fact]
    public void Library_counts_match_what_each_entry_opens_and_tags_ignore_case()
    {
        var groups = Small.Library(Today);
        Assert.Equal(["Documents", "Folders", "Tags"], groups.Select(g => g.Name));
        Assert.Equal([("Bare", 0), ("Home", 2)], groups[1].Select(e => (e.Title, e.Count)));
        Assert.Equal(2, groups[2].Count);
        Assert.All(groups.SelectMany(g => g), e => Assert.Equal(Small.Find(e.Filter, "", Today).Count, e.Count));
        Assert.Equal("Documents", Assert.Single(VaultSnapshot.Empty.Library(Today)).Name);
    }

    [Fact]
    public void Subfolders_follow_their_folder_and_count_towards_it()
    {
        var inner = new VaultFolder(Guid.CreateVersion7(), "Attic") { ParentId = Home.Id };
        var deepest = new VaultFolder(Guid.CreateVersion7(), "Box") { ParentId = inner.Id };
        var data = Small with { Folders = [deepest, inner, Home, Bare], Documents = [.. Small.Documents, Doc("Boxed", deepest, 1, "")] };

        Assert.Equal([("Bare", 0), ("Home", 0), ("Home / Attic", 1), ("Home / Attic / Box", 2)], data.FolderTree().Select(f => (f.Path, f.Depth)));
        Assert.Equal([("Bare", 0), ("Home", 3), ("Attic", 1), ("Box", 1)], data.Library(Today)[1].Select(e => (e.Title, e.Count)));
        Assert.Equal("Home / Attic / Box", data.FolderName(deepest.Id));
        Assert.Equal(["Boxed"], data.Find(new(LibraryView.Folder, FolderId: inner.Id), "", Today).Select(d => d.Title));
        Assert.True(data.FoldersWithin(Home.Id).SetEquals([Home.Id, inner.Id, deepest.Id]));
    }

    [Theory]
    [InlineData(500, "500 bytes")]
    [InlineData(65_536, "64 KB")]
    [InlineData(1_258_291, "1.2 MB")]
    public void Attachment_sizes_are_readable(long bytes, string expected) =>
        Assert.Equal(expected, new Attachment(Guid.Empty, Guid.Empty, "a", bytes).Size);

    [Fact]
    public void Tags_are_split_trimmed_and_not_repeated() =>
        Assert.Equal(["work", "big idea"], VaultDocument.ParseTags(" work, big idea,, Work "));

    [Fact]
    public void Saved_text_has_no_colors_but_keeps_its_words() =>
        Assert.Equal(@"{\rtf1 \b\cf0 one\cf0\par \\cf3}",
            Rtf.WithoutColors(@"{\rtf1{\colortbl ;\red255\green255\blue255;} \b\cf1 one\cf12\par \\cf3}"));

    [Fact]
    public void Rtf_escapes_what_would_otherwise_be_commands()
    {
        var rtf = Rtf.FromPlainText("a\\b {c}\r\ncaf\u00e9");
        Assert.Contains(@"a\\b \{c\}\par ", rtf);
        Assert.Contains(@"caf\u233?\par ", rtf);
    }
}
