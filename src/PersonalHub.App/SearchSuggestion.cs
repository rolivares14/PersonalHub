namespace PersonalHub.App;

/// <summary>A line under the search box. Target is a page, a record, or the words to search for.</summary>
public sealed record SearchSuggestion(string Title, string Detail, string Glyph, object Target)
{
    public override string ToString() => Title;
}
