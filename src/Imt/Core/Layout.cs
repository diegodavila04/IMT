using System.Drawing;

namespace Imt.Core;

public static class Layout
{
    /// Largest font size in [min, max] whose wrapped text fits `boxHeight`.
    /// If even `min` overflows, returns `min` and the height the block has to grow to.
    public static (double Size, double Height) FitFont(Func<double, double> heightAt, double boxHeight, double min, double max)
    {
        if (heightAt(min) > boxHeight) return (min, heightAt(min));
        double lo = min, hi = Math.Max(min, max);
        if (heightAt(hi) <= boxHeight) return (hi, heightAt(hi));
        for (var i = 0; i < 12; i++)
        {
            var mid = (lo + hi) / 2;
            if (heightAt(mid) <= boxHeight) lo = mid; else hi = mid;
        }
        return (lo, heightAt(lo));
    }

    /// Per-channel median of the pixels around a text box: its background color, ignoring the few text pixels.
    public static (byte R, byte G, byte B) Median(IReadOnlyList<(byte R, byte G, byte B)> pixels)
    {
        if (pixels.Count == 0) return (255, 255, 255);
        static byte Mid(IEnumerable<byte> values) { var a = values.Order().ToArray(); return a[a.Length / 2]; }
        return (Mid(pixels.Select(p => p.R)), Mid(pixels.Select(p => p.G)), Mid(pixels.Select(p => p.B)));
    }

    /// Dark background -> white text, light background -> black text.
    public static bool IsDark((byte R, byte G, byte B) c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B < 128;

    public static RectangleF Union(IEnumerable<RectangleF> boxes) => boxes.Aggregate(RectangleF.Union);

    /// Where a translated block goes, and its font size.
    public readonly record struct Placed(RectangleF Box, double Size);

    /// Sizes and places the translated blocks so none hides another. Each block first tries its own box, shrinking the font
    /// down to `min`; text that still does not fit widens into the free room to its right (up to `right`), and only then
    /// grows down, pushing the blocks below it. `measure(i, size, width)`: what block i's text needs at that font and width.
    public static List<Placed> Arrange(IReadOnlyList<RectangleF> boxes, IReadOnlyList<double> maxSizes, double min, float right,
        Func<int, double, double, SizeF> measure)
    {
        var free = Separate(boxes);
        var placed = new List<Placed>(free.Length);
        for (var i = 0; i < free.Length; i++)
        {
            var index = i;
            var box = free[i];
            var (size, height) = FitFont(s => measure(index, s, box.Width).Height, box.Height, min, maxSizes[i]);
            if (height > box.Height)
            {
                // Free room to the right: up to the next block on the same rows, or the edge of the snip.
                var limit = free.Where((other, j) => j != index && other.Left > box.Left && Shared(other.Top, other.Bottom, box.Top, box.Bottom) > 1)
                    .Select(other => other.Left).DefaultIfEmpty(right).Min();
                var room = Math.Max(box.Width, limit - box.Left);
                (size, height) = FitFont(s => measure(index, s, room).Height, box.Height, min, maxSizes[i]);
                box.Width = Math.Max(box.Width, Math.Min(room, measure(index, size, room).Width));
            }
            box.Height = (float)Math.Max(box.Height, height);
            placed.Add(new Placed(box, size));
        }

        // Top to bottom, a block starts below every earlier block it shares columns with.
        var order = Enumerable.Range(0, free.Length).OrderBy(i => free[i].Top).ThenBy(i => free[i].Left).ToList();
        for (var k = 0; k < order.Count; k++)
        {
            var box = placed[order[k]].Box;
            foreach (var above in order.Take(k).Select(j => placed[j].Box))
                if (Shared(above.Left, above.Right, box.Left, box.Right) > 1) box.Y = Math.Max(box.Y, above.Bottom);
            placed[order[k]] = placed[order[k]] with { Box = box };
        }
        return placed;
    }

    // The OCR boxes of tight lines overlap by up to half a line, so a block drawn over its whole box hides the bottom of the
    // one above. Each overlap is split down the middle, across its thin side (top to bottom for lines, side to side for
    // pieces of a row). Along a side where one box contains the other there is no middle, so that overlap stays.
    static RectangleF[] Separate(IReadOnlyList<RectangleF> boxes)
    {
        var free = boxes.ToArray();
        for (var i = 0; i < free.Length; i++)
            for (var j = 0; j < free.Length; j++)
            {
                RectangleF a = boxes[i], b = boxes[j];
                var across = Shared(a.Left, a.Right, b.Left, b.Right);
                var down = Shared(a.Top, a.Bottom, b.Top, b.Bottom);
                if (across <= 0 || down <= 0) continue;
                if (down <= across && a.Top < b.Top && a.Bottom < b.Bottom) // a above b
                {
                    var middle = (b.Top + a.Bottom) / 2;
                    free[i] = RectangleF.FromLTRB(free[i].Left, free[i].Top, free[i].Right, Math.Min(free[i].Bottom, middle));
                    free[j] = RectangleF.FromLTRB(free[j].Left, Math.Max(free[j].Top, middle), free[j].Right, free[j].Bottom);
                }
                else if (across < down && a.Left < b.Left && a.Right < b.Right) // a left of b
                {
                    var middle = (b.Left + a.Right) / 2;
                    free[i] = RectangleF.FromLTRB(free[i].Left, free[i].Top, Math.Min(free[i].Right, middle), free[i].Bottom);
                    free[j] = RectangleF.FromLTRB(Math.Max(free[j].Left, middle), free[j].Top, free[j].Right, free[j].Bottom);
                }
            }
        return free;
    }

    // How much two spans of one axis overlap (negative: the gap between them).
    static float Shared(float start1, float end1, float start2, float end2) => Math.Min(end1, end2) - Math.Max(start1, start2);
}
