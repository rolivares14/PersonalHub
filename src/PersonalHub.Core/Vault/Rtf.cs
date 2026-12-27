using System.Text;
using System.Text.RegularExpressions;

namespace PersonalHub.Core.Vault;

/// <summary>Writes the small amount of RTF needed to bring plain text into the editor.</summary>
public static partial class Rtf
{
    // Sizes are in half points. 21 is the app's normal 14 pixel text.
    private const string Start = @"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil Segoe UI Variable;}{\f1\froman\fcharset2 Symbol;}}\f0\fs21 ";

    public static string FromPlainText(string text) =>
        Start + string.Concat(text.ReplaceLineEndings("\n").Split('\n').Select(Paragraph)) + "}";

    /// <summary>Lines starting with "## ", "### ", or "- " become headings and bullets.</summary>
    public static string FromOutline(string text) =>
        Start + string.Concat(text.ReplaceLineEndings("\n").Split('\n').Select(line =>
            line.StartsWith("### ") ? @"\pard\sb160\sa120\b\fs24 " + Escape(line[4..]) + @"\b0\fs21\par "
            : line.StartsWith("## ") ? @"\pard\sb160\sa120\b\fs30 " + Escape(line[3..]) + @"\b0\fs21\par "
            : line.StartsWith("- ") ? @"\pard{\pntext\f1\'B7\tab}{\*\pn\pnlvlblt\pnf1\pnindent0{\pntxtb\'B7}}\fi-280\li400\sa120 " + Escape(line[2..]) + @"\par "
            : Paragraph(line))) + "}";

    /// <summary>Text color belongs to the light or dark theme, so it is not part of what gets saved.</summary>
    public static string WithoutColors(string rtf) => ColorUse().Replace(ColorTable().Replace(rtf, ""), "${1}0");

    [GeneratedRegex(@"\{\\colortbl[^}]*\}")]
    private static partial Regex ColorTable();

    // An even number of backslashes in front means the text itself says "\cf1".
    [GeneratedRegex(@"(?<=(?<!\\)(?:\\\\)*)(\\(?:cf|cb|highlight))\d+")]
    private static partial Regex ColorUse();

    private static string Paragraph(string line) => @"\pard\sa120 " + Escape(line) + @"\par ";

    private static string Escape(string text)
    {
        var result = new StringBuilder();
        foreach (var c in text)
        {
            _ = c switch
            {
                '\\' or '{' or '}' => result.Append('\\').Append(c),
                '\t' => result.Append(@"\tab "),
                < ' ' => result,
                > '~' => result.Append(@"\u").Append((short)c).Append('?'),
                _ => result.Append(c),
            };
        }

        return result.ToString();
    }
}
