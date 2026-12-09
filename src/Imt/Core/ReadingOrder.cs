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
    /// everything else reads in rows top-to-bottom, left-to-right, with the pieces of one line joined back.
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
        return [.. rows.SelectMany(r => JoinPieces(r.OrderBy(l => l.Box.Left)))];
    }

    // The OCR sometimes breaks one line in two, often at a comma ("哈哈好啊，" + "七点见"), and then each piece was
    // translated and drawn on its own. Pieces of one line touch or overlap; separate labels, menus or buttons leave a
    // gap of about a character or more, and a different text size means a different element.
    static List<OcrLine> JoinPieces(IEnumerable<OcrLine> leftToRight)
    {
        var joined = new List<OcrLine>();
        foreach (var piece in leftToRight)
        {
            if (joined.Count > 0 && joined[^1] is var left
                && piece.Box.Left - left.Box.Right < Math.Min(left.Box.Height, piece.Box.Height) / 2
                && Math.Max(left.Box.Height, piece.Box.Height) < 1.5f * Math.Min(left.Box.Height, piece.Box.Height))
            {
                var space = NoSpace(left.Text[^1]) || NoSpace(piece.Text[0]) ? "" : " ";
                joined[^1] = new OcrLine(left.Text + space + piece.Text, RectangleF.Union(left.Box, piece.Box));
            }
            else
                joined.Add(piece);
        }
        return joined;
    }

    // Chinese and Japanese are written without spaces (Korean uses them, so Hangul is not here).
    static bool NoSpace(char c) => c is >= '　' and <= 'ヿ' or >= '㐀' and <= '鿿' or >= '豈' and <= '﫿' or >= '＀' and <= '￯';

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
