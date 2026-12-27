using System.IO.Compression;
using System.Text;
using System.Xml;
using PersonalHub.Core.Vault;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace PersonalHub.Data;

/// <summary>Reads the wording out of files so that it can be searched.</summary>
public static class FileText
{
    private const int LongestText = 5_000_000;
    private const long LargestTextFile = 20 * 1024 * 1024;

    private static readonly HashSet<string> TextKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".csv", ".tsv", ".log", ".json", ".xml", ".yaml", ".yml", ".ini", ".html", ".htm", ".css",
        ".js", ".ts", ".cs", ".py", ".java", ".c", ".cpp", ".h", ".go", ".rs", ".sql", ".ps1", ".sh", ".xaml",
    };

    /// <summary>Returns nothing for damaged, locked, and unknown kinds of files.</summary>
    public static string Read(string path)
    {
        try
        {
            var kind = Path.GetExtension(path).ToLowerInvariant();
            var text = kind switch
            {
                ".pdf" => FromPdf(path),
                ".docx" => FromOffice(path, "word/"),
                ".pptx" => FromOffice(path, "ppt/slides/"),
                ".xlsx" => FromOffice(path, "xl/sharedStrings.xml"),
                _ when TextKinds.Contains(kind) && new FileInfo(path).Length <= LargestTextFile => File.ReadAllText(path),
                _ => "",
            };
            return text.Length > LongestText ? text[..LongestText] : text;
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OutOfMemoryException))
        {
            return "";
        }
    }

    private static string FromPdf(string path)
    {
        using var pdf = new PdfWords(File.ReadAllBytes(path));
        var text = new StringBuilder();
        for (var page = 1; page <= pdf.Pages && text.Length < LongestText; page++)
        {
            text.AppendJoin(' ', pdf.OnPage(page).Select(w => w.Text)).Append('\n');
        }

        return text.ToString().Trim();
    }

    /// <summary>Office files are zipped XML, with the wording in elements called "t".</summary>
    private static string FromOffice(string path, string part)
    {
        var text = new StringBuilder();
        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(part, StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var xml = XmlReader.Create(stream);
            var isText = false;
            while (text.Length < LongestText && xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element) isText = xml.LocalName == "t" && !xml.IsEmptyElement;
                else if (xml.NodeType == XmlNodeType.EndElement)
                {
                    isText = false;
                    if (xml.LocalName is "p" or "si") text.Append('\n');
                }
                else if (isText) text.Append(xml.Value);
            }
        }

        return text.ToString().Trim();
    }
}

/// <summary>The words of a PDF and where they are on each page.</summary>
/// <remarks>
/// Only words are read. PdfPig up to 0.1.16 can be crashed by a crafted file through TryGetForm and
/// GetOptionalContents (CVE-2026-135173 and CVE-2026-150677), so do not call those before it is fixed.
/// </remarks>
public sealed class PdfWords(byte[] file) : IDisposable
{
    private readonly PdfDocument _pdf = PdfDocument.Open(file);

    public int Pages => _pdf.NumberOfPages;

    /// <summary>Pages are counted from 1. A page that cannot be read has no words.</summary>
    public IReadOnlyList<PdfWord> OnPage(int number)
    {
        lock (_pdf)
        {
            try
            {
                var page = _pdf.GetPage(number);

                // The usual way of finding words only works along level lines.
                var isLevel = page.Letters.Count(l => l.TextOrientation == TextOrientation.Horizontal) * 2 >= page.Letters.Count;
                return (isLevel ? page.GetWords() : page.GetWords(NearestNeighbourWordExtractor.Instance))
                    .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                    .Select(w =>
                    {
                        // PDFs measure from the bottom of the page.
                        var box = w.BoundingBox;
                        PdfPoint[] corners = [box.TopLeft, box.TopRight, box.BottomLeft, box.BottomRight];
                        return new PdfWord(w.Text, PdfBox.Between(
                            corners.Min(c => c.X) / page.Width, 1 - (corners.Max(c => c.Y) / page.Height),
                            corners.Max(c => c.X) / page.Width, 1 - (corners.Min(c => c.Y) / page.Height)));
                    })
                    .ToList();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return [];
            }
        }
    }

    public void Dispose()
    {
        lock (_pdf) _pdf.Dispose();
    }
}
