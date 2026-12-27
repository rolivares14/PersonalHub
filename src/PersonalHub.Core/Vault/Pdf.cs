using System.Text;

namespace PersonalHub.Core.Vault;

/// <summary>An area of a page. Everything is a fraction of the page's size, measured from its top left corner.</summary>
public sealed record PdfBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public static PdfBox Between(double x1, double y1, double x2, double y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    public bool Contains(double x, double y) => x >= X && x <= Right && y >= Y && y <= Bottom;

    public PdfBox With(PdfBox other)
    {
        var (x, y) = (Math.Min(X, other.X), Math.Min(Y, other.Y));
        return new(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    /// <summary>How far outside the box a point is. Lines count for more than columns, as they do when reading.</summary>
    internal double Distance(double x, double y) =>
        Math.Max(0, Math.Max(X - x, x - Right)) + (4 * Math.Max(0, Math.Max(Y - y, y - Bottom)));

    internal bool IsOnLineOf(PdfBox other) =>
        Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y) > Math.Min(Height, other.Height) / 2;
}

public sealed record PdfWord(string Text, PdfBox Box);

/// <summary>A highlight on a page of an attached PDF. Without boxes it is a note about the whole page.</summary>
public sealed record PdfMark(Guid Id, Guid AttachmentId, int Page) : IRecord
{
    public IReadOnlyList<PdfBox> Boxes { get; init; } = [];
    public string Quote { get; init; } = "";
    public string Note { get; init; } = "";

    public string Title => Quote.Length > 0 ? Quote : Note.Length > 0 ? Note : "Highlighted area";
    public string Detail => Quote.Length > 0 ? Note : "";
    public string PageText => $"Page {Page}";

    public override string ToString() => Title;
}

public sealed record PdfSelection(string Text, IReadOnlyList<PdfBox> Boxes)
{
    /// <summary>
    /// Everything from the word nearest the first point to the word nearest the second, one box for each line.
    /// A page without words, such as a scan, gives the area between the points.
    /// </summary>
    public static PdfSelection Between(IReadOnlyList<PdfWord> words, double x1, double y1, double x2, double y2)
    {
        if (words.Count == 0) return new("", [PdfBox.Between(x1, y1, x2, y2)]);
        int Nearest(double x, double y) => Enumerable.Range(0, words.Count).MinBy(i => words[i].Box.Distance(x, y));
        var (a, b) = (Nearest(x1, y1), Nearest(x2, y2));
        var boxes = new List<PdfBox>();
        var text = new StringBuilder();
        for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++)
        {
            var word = words[i];
            if (text.Length > 0) text.Append(' ');
            text.Append(word.Text);
            if (boxes.Count > 0 && word.Box.X >= boxes[^1].X && word.Box.IsOnLineOf(boxes[^1])) boxes[^1] = boxes[^1].With(word.Box);
            else boxes.Add(word.Box);
        }

        return new(text.ToString(), boxes);
    }
}
