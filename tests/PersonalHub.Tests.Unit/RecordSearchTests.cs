using PersonalHub.Core.Finance;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Search;
using PersonalHub.Core.Vault;

namespace PersonalHub.Tests.Unit;

public class RecordSearchTests
{
    private static readonly Project Shed = new(Guid.CreateVersion7(), "Shed") { Description = "Garden build" };
    private static readonly Account Main = new(Guid.CreateVersion7(), "Everyday", AccountKind.Checking);
    private static readonly VaultDocument Plan = new(Guid.CreateVersion7(), "Plan")
    {
        Tags = ["outdoors"],
        Text = string.Concat(Enumerable.Repeat("filler ", 40)) + "buy\nnails today " + string.Concat(Enumerable.Repeat("filler ", 40)),
    };

    private static readonly RecordSearch Search = new(
        new() { Projects = [Shed], Tasks = [new(Guid.CreateVersion7(), Shed.Id, "Buy nails")], Journal = [new(Guid.CreateVersion7(), new(2026, 3, 1), "Began")] },
        new() { Documents = [new(Guid.CreateVersion7(), "Other") { Text = "a plan", Edited = DateTime.Now }, Plan] },
        new()
        {
            Accounts = [Main],
            Transactions = [new(Guid.CreateVersion7(), new(2026, 3, 2), "Hardware shop", TransactionKind.Expense, 1240.5m, Main.Id) { Category = "Garden" }],
        }, []);

    private static IEnumerable<string> Titles(string query) => Search.Find(query).SelectMany(g => g).Select(r => r.Title);

    [Theory]
    [InlineData("nails BUY", "Plan,Buy nails")]
    [InlineData("garden", "Shed,Hardware shop")]
    [InlineData("outdoors", "Plan")]
    [InlineData("everyday", "Everyday,Hardware shop")]
    [InlineData("1240.50", "Hardware shop")]
    [InlineData("shed nails", "Buy nails")]
    [InlineData("nails zebra", "")]
    [InlineData("  ", "")]
    public void Every_word_has_to_match_somewhere_in_the_record(string query, string expected) =>
        Assert.Equal(expected, string.Join(",", Titles(query)));

    [Fact]
    public void Title_matches_come_first() => Assert.Equal(["Plan", "Other"], Titles("plan"));

    [Fact]
    public void Result_quotes_the_text_around_the_match()
    {
        var detail = Search.Find("nails")[0][0].Detail;
        Assert.StartsWith("Inbox \u00B7 \u2026", detail);
        Assert.Contains("buy nails today", detail);
        Assert.EndsWith("\u2026", detail);
    }

    [Fact]
    public void Blank_details_do_not_leave_a_separator() => Assert.Equal("Mar 1, 2026", Search.Find("began")[0][0].Detail);
}
