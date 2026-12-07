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
}
