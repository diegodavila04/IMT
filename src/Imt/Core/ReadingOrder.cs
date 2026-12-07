using System.Drawing;

namespace Imt.Core;

/// One line found by the OCR; the box is in pixels of the snipped image.
public sealed record OcrLine(string Text, RectangleF Box)
{
    public bool IsVertical => Box.Height > Box.Width * 1.5f && Text.Length > 1;
}

public static class ReadingOrder
{
    /// Vertical CJK (manga) reads in columns right-to-left, and the columns of one speech bubble become one line;
    /// everything else reads in rows top-to-bottom, left-to-right.
    public static List<OcrLine> Sort(IReadOnlyCollection<OcrLine> lines)
    {
        if (lines.Count(l => l.IsVertical) * 2 > lines.Count)
            return MergeColumns([.. lines.OrderByDescending(l => l.Box.Right).ThenBy(l => l.Box.Top)]);

        var rows = new List<List<OcrLine>>();
        foreach (var line in lines.OrderBy(l => Middle(l.Box)))
        {
            // Same row when the vertical centers are closer than half the smaller line height.
            var row = rows.Count > 0 ? rows[^1] : null;
            if (row is not null && Math.Abs(Middle(line.Box) - Middle(row[0].Box)) < Math.Min(line.Box.Height, row[0].Box.Height) / 2)
                row.Add(line);
            else
                rows.Add([line]);
        }
        return [.. rows.SelectMany(r => r.OrderBy(l => l.Box.Left))];
    }

    // Columns closer than one column width that overlap vertically belong to the same speech bubble.
    static List<OcrLine> MergeColumns(List<OcrLine> rightToLeft)
    {
        var merged = new List<OcrLine>();
        foreach (var column in rightToLeft)
        {
            if (merged.Count > 0 && merged[^1] is var previous
                && previous.Box.Left - column.Box.Right < Math.Max(column.Box.Width, previous.Box.Width)
                && Overlap(previous.Box, column.Box) > 0.3f * Math.Min(previous.Box.Height, column.Box.Height))
                merged[^1] = new OcrLine(previous.Text + column.Text, RectangleF.Union(previous.Box, column.Box));
            else
                merged.Add(column);
        }
        return merged;
    }

    static float Overlap(RectangleF a, RectangleF b) => Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);

    static float Middle(RectangleF r) => r.Top + r.Height / 2;
}
