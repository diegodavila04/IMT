using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Drawing = System.Drawing;
using Path = System.Windows.Shapes.Path;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace Imt;

/// Frozen copy of one monitor that dims everything except the rectangle being dragged (like Win+Shift+S).
sealed class SnipWindow : Window
{
    readonly Action<SnipWindow, Drawing.Rectangle?> _done; // selection in screen pixels, null = cancelled
    readonly Path _dim = new();
    readonly Rectangle _frame = new() { StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
    Point? _start;

    public Shot Shot { get; }

    public SnipWindow(Shot shot, Settings settings, Action<SnipWindow, Drawing.Rectangle?> done)
    {
        Shot = shot;
        _done = done;
        _dim.Fill = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Clamp(settings.DimOpacity, 0, 0.85)), 0, 0, 0));
        _frame.Stroke = new SolidColorBrush(settings.AccentColor);
        Title = "Snip to translate";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;

        var marks = new Canvas();
        marks.Children.Add(_frame);
        // What to do, like the bar of Win+Shift+S; hidden while dragging so it never covers the text being selected.
        var colors = ResultWindow.BarColors(settings.LightBar);
        var hint = new Border
        {
            Background = colors.Background,
            BorderBrush = colors.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(16, 8, 16, 8),
            Margin = new Thickness(0, 28, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Child = new TextBlock { Text = "Drag over the text to translate   ·   Esc to cancel", Foreground = colors.Text, FontSize = 14 },
        };
        var root = new Grid();
        root.Children.Add(new Image { Source = ScreenCapture.ToBitmapSource(shot.Image), Stretch = Stretch.Fill });
        root.Children.Add(_dim);
        root.Children.Add(marks);
        root.Children.Add(hint);
        Content = root;

        var b = shot.Bounds;
        SourceInitialized += (_, _) => Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, Native.SWP_SHOWWINDOW);
        Loaded += (_, _) => { Dim(null); Activate(); Focus(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) _done(this, null); };
        MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(this); CaptureMouse(); hint.Visibility = Visibility.Collapsed; };
        MouseMove += (_, e) => { if (_start is { } s) Dim(new Rect(s, e.GetPosition(this))); };
        MouseLeftButtonUp += (_, e) =>
        {
            if (_start is not { } s) return;
            _start = null;
            ReleaseMouseCapture();
            var selection = ToScreen(new Rect(s, e.GetPosition(this)));
            if (selection.Width < 8 || selection.Height < 8) { Dim(null); hint.Visibility = Visibility.Visible; return; } // a click, not a selection
            _done(this, selection);
        };
    }

    void Dim(Rect? selection)
    {
        Geometry all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        _dim.Data = selection is { } r ? new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(r)) : all;
        _frame.Visibility = selection is null ? Visibility.Collapsed : Visibility.Visible;
        if (selection is not { } f) return;
        Canvas.SetLeft(_frame, f.X);
        Canvas.SetTop(_frame, f.Y);
        _frame.Width = f.Width;
        _frame.Height = f.Height;
    }

    // Window units (DIPs) -> physical screen pixels, clamped to this monitor.
    Drawing.Rectangle ToScreen(Rect r)
    {
        var b = Shot.Bounds;
        double sx = b.Width / ActualWidth, sy = b.Height / ActualHeight;
        int left = Math.Clamp((int)Math.Round(r.Left * sx), 0, b.Width), top = Math.Clamp((int)Math.Round(r.Top * sy), 0, b.Height);
        int right = Math.Clamp((int)Math.Round(r.Right * sx), 0, b.Width), bottom = Math.Clamp((int)Math.Round(r.Bottom * sy), 0, b.Height);
        return new Drawing.Rectangle(b.X + left, b.Y + top, right - left, bottom - top);
    }
}
