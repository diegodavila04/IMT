using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;

namespace Imt;

/// A frozen picture of one monitor, in physical pixels (the app is per-monitor DPI aware).
sealed record Shot(Rectangle Bounds, Bitmap Image) : IDisposable
{
    public void Dispose() => Image.Dispose();
}

static class ScreenCapture
{
    public static List<Shot> CaptureAll() => [.. WinForms.Screen.AllScreens.Select(screen =>
    {
        var b = screen.Bounds;
        var bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Left, b.Top, 0, 0, b.Size, CopyPixelOperation.SourceCopy);
        return new Shot(b, bmp);
    })];

    public static BitmapSource ToBitmapSource(Bitmap bmp)
    {
        var handle = bmp.GetHbitmap();
        try
        {
            var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(handle, 0, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally { Native.DeleteObject(handle); }
    }

    public static byte[] ToPng(Bitmap bmp)
    {
        using var stream = new MemoryStream();
        bmp.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
