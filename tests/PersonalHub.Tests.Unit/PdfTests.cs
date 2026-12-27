using PersonalHub.Core.Vault;
using PersonalHub.Data;

namespace PersonalHub.Tests.Unit;

public class PdfTests
{
    private static readonly PdfWord[] Words =
    [
        new("One", new(0.1, 0.1, 0.1, 0.02)), new("two", new(0.25, 0.1, 0.1, 0.02)), new("three", new(0.4, 0.1, 0.1, 0.02)),
        new("four", new(0.1, 0.15, 0.1, 0.02)), new("five", new(0.25, 0.15, 0.1, 0.02)),
    ];

    [Theory]
    [InlineData(0.3, 0.11, 0.28, 0.16, "two three four five", 2)]
    [InlineData(0.28, 0.16, 0.3, 0.11, "two three four five", 2)] // Dragging upwards selects the same words.
    [InlineData(0.12, 0.11, 0.18, 0.11, "One", 1)]
    [InlineData(0.9, 0.1, 0.9, 0.11, "three", 1)] // Beside a line still means that line.
    public void Dragging_selects_whole_words_line_by_line(double x1, double y1, double x2, double y2, string text, int lines)
    {
        var selection = PdfSelection.Between(Words, x1, y1, x2, y2);

        Assert.Equal((text, lines), (selection.Text, selection.Boxes.Count));
    }

    [Fact]
    public void A_scan_is_highlighted_by_area()
    {
        var selection = PdfSelection.Between([], 0.6, 0.5, 0.2, 0.4);

        Assert.Equal("", selection.Text);
        var box = Assert.Single(selection.Boxes);
        Assert.Equal((0.2, 0.4, 0.6, 0.5), (box.X, box.Y, Math.Round(box.Right, 9), Math.Round(box.Bottom, 9)));
    }

    [Fact]
    public void Words_are_found_where_they_are_drawn()
    {
        using var pdf = new PdfWords(SampleData.Pdf("Sample title"));

        Assert.Equal(3, pdf.Pages);
        var first = pdf.OnPage(1)[0];
        Assert.Equal("Sample", first.Text);
        Assert.InRange(first.Box.X, 56 / 595.0 - 0.01, 56 / 595.0 + 0.01);
        Assert.InRange(first.Box.Bottom, 1 - (760 / 842.0) - 0.01, 1 - (760 / 842.0) + 0.01);
    }

    [Fact]
    public void Damaged_files_have_no_text()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "not really a pdf");
        try
        {
            Assert.Equal("", FileText.Read(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Markdown_keeps_headings_lists_and_emphasis()
    {
        OutlineLine[] lines =
        [
            new(LineKind.LargeHeading, [new("Title", Bold: true)]),
            new(LineKind.Text, [new("Some "), new("bold ", Bold: true), new("words", Italic: true)]),
            new(LineKind.Text, []),
            new(LineKind.Bullet, [new("a")]),
            new(LineKind.Bullet, [new("b")]),
            new(LineKind.Number, [new("x")]),
            new(LineKind.Number, [new("y")]),
        ];

        Assert.Equal("## Title\n\nSome **bold** *words*\n\n- a\n- b\n\n1. x\n2. y\n", Outline.ToMarkdown(lines).ReplaceLineEndings("\n"));
    }
}
