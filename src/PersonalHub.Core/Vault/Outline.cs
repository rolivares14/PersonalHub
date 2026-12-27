using System.Text;

namespace PersonalHub.Core.Vault;

public enum LineKind { Text, LargeHeading, SmallHeading, Bullet, Number }

public sealed record OutlineRun(string Text, bool Bold = false, bool Italic = false);

public sealed record OutlineLine(LineKind Kind, IReadOnlyList<OutlineRun> Runs);

public static class Outline
{
    /// <summary>Writes a document as Markdown, with a blank line between anything that is not one list.</summary>
    public static string ToMarkdown(IReadOnlyList<OutlineLine> lines)
    {
        var result = new StringBuilder();
        var number = 0;
        LineKind? before = null;
        foreach (var line in lines)
        {
            number = line.Kind == LineKind.Number ? number + 1 : 0;
            var isHeading = line.Kind is LineKind.LargeHeading or LineKind.SmallHeading;
            var text = string.Concat(line.Runs.Select(r => isHeading ? r.Text : Marked(r))).TrimEnd();
            if (text.Length == 0)
            {
                before = null;
                continue;
            }

            var isSameList = before == line.Kind && (line.Kind is LineKind.Bullet or LineKind.Number);
            if (result.Length > 0 && !isSameList) result.AppendLine();
            result.Append(line.Kind switch
            {
                LineKind.LargeHeading => "## ",
                LineKind.SmallHeading => "### ",
                LineKind.Bullet => "- ",
                LineKind.Number => $"{number}. ",
                _ => "",
            }).AppendLine(text);
            before = line.Kind;
        }

        return result.ToString();
    }

    /// <summary>Markdown only accepts the stars right against the words, so spaces stay outside of them.</summary>
    private static string Marked(OutlineRun run)
    {
        var words = run.Text.Trim();
        var stars = (run.Bold ? "**" : "") + (run.Italic ? "*" : "");
        if (words.Length == 0 || stars.Length == 0) return run.Text;
        var start = run.Text.IndexOf(words, StringComparison.Ordinal);
        return run.Text[..start] + stars + words + stars + run.Text[(start + words.Length)..];
    }
}
