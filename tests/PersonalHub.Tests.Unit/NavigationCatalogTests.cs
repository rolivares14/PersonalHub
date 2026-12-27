using PersonalHub.Core.Navigation;

namespace PersonalHub.Tests.Unit;

public class NavigationCatalogTests
{
    [Fact]
    public void Keys_are_unique() =>
        Assert.Equal(NavigationCatalog.All.Count, NavigationCatalog.All.Select(d => d.Key).Distinct().Count());

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Blank_search_lists_every_page(string? query) =>
        Assert.Equal(NavigationCatalog.All, NavigationCatalog.Search(query));

    [Theory]
    [InlineData("fin", "finance")]
    [InlineData("VAULT", "vault")]
    [InlineData("journal", "journal")]
    [InlineData("proj", "projects")]
    [InlineData("rem", "reminders")]
    public void Best_title_match_comes_first(string query, string expectedKey) =>
        Assert.Equal(expectedKey, NavigationCatalog.Search(query)[0].Key);

    [Fact]
    public void Unknown_search_finds_nothing() => Assert.Empty(NavigationCatalog.Search("zzzz"));

    [Fact]
    public void Find_handles_unknown_keys()
    {
        Assert.Equal("Dashboard", NavigationCatalog.Find("DASHBOARD")?.Title);
        Assert.Null(NavigationCatalog.Find("nope"));
        Assert.Null(NavigationCatalog.Find(null));
    }
}
