using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Imt.Core;
using Drawing = System.Drawing;

namespace Imt;

/// The snipped region frozen in place, with the translation painted over the original text (like Circle to Search).
sealed class ResultWindow : Window
{
    const double MinFont = 13; // screen pixels at 100% text size; smaller is hard to read, so blocks grow instead
    // Hover, focus and pressed tints are neutral gray so they work on both the dark and the light toolbar.
    static readonly ControlTemplate FlatButton = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="Button" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border x:Name="b" Background="{TemplateBinding Background}" CornerRadius="14" Padding="{TemplateBinding Padding}">
            <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Center" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#30888888" /></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="Background" Value="#48888888" /></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Background" Value="#60888888" /></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    /// Toolbar colors for the dark (default) or the light theme; the panel's preview uses the same ones.
    public static (Brush Background, Brush Border, Brush Text, Brush Muted, Brush Error) BarColors(bool light) => light
        ? (new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)), new SolidColorBrush(Color.FromRgb(0xDA, 0xDC, 0xE0)),
           new SolidColorBrush(Color.FromRgb(0x20, 0x21, 0x24)), new SolidColorBrush(Color.FromRgb(0x5F, 0x63, 0x68)), new SolidColorBrush(Color.FromRgb(0xC5, 0x22, 0x1F)))
        : (new SolidColorBrush(Color.FromArgb(0xF2, 0x20, 0x21, 0x24)), new SolidColorBrush(Color.FromRgb(0x5F, 0x63, 0x68)),
           Brushes.White, new SolidColorBrush(Color.FromRgb(0xBD, 0xC1, 0xC6)), new SolidColorBrush(Color.FromRgb(0xF2, 0x8B, 0x82)));

    /// The chosen font for translations, with fallbacks so Chinese, Japanese and Korean targets still render.
    public static FontFamily TranslationFont(string font) => new($"{font}, Microsoft YaHei UI, Yu Gothic UI, Malgun Gothic");

    readonly Drawing.Rectangle _region;
    readonly bool _barAbove;
    readonly byte[] _png, _pixels; // _pixels: BGRA, to sample background colors
    readonly int _width, _height;
    readonly Settings _settings;
    readonly Task<OcrEngine> _ocr;
    readonly Translator _translator;
    readonly Dictionary<string, Translation> _cache = [];
    readonly (Brush Background, Brush Border, Brush Text, Brush Muted, Brush Error) _colors;
    readonly FontFamily _font;
    readonly double _textScale;
    readonly Grid _view; // the snip in its own pixels; a LayoutTransform maps them 1:1 onto screen pixels
    readonly Canvas _overlay = new();
    readonly Border _shimmer = new() { IsHitTestVisible = false };
    readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), MaxWidth = 380, TextWrapping = TextWrapping.Wrap };
    readonly Button _source, _target, _toggle;
    nint _hwnd;
    List<OcrLine> _lines = [];
    Translation? _shown;
    string? _sourceOverride;
    bool _pickerOpen;
    bool _closing; // Close() deactivates the window: Deactivated must not call Close() a second time
    CancellationTokenSource _cts = new();

    public ResultWindow(Drawing.Bitmap crop, Drawing.Rectangle region, Drawing.Rectangle workArea, Settings settings, Task<OcrEngine> ocr, Translator translator)
    {
        _region = region;
        _barAbove = region.Bottom + 80 > workArea.Bottom; // no room for the toolbar below the snip
        _settings = settings;
        _ocr = ocr;
        _translator = translator;
        _colors = BarColors(settings.LightBar);
        _font = TranslationFont(settings.TextFont);
        _textScale = Math.Clamp(settings.TextScale, 0.7, 1.5);
        var accent = settings.AccentColor;
        _png = ScreenCapture.ToPng(crop);
        var image = ScreenCapture.ToBitmapSource(crop);
        _width = image.PixelWidth;
        _height = image.PixelHeight;
        _pixels = new byte[_width * _height * 4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(_pixels, _width * 4, 0);

        Title = "Translation";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;

        // Everything inside _view is in pixels of the snip (a Viewbox here stretched to the window's default width).
        var picture = new Image { Source = image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
        _shimmer.Background = new SolidColorBrush(Color.FromArgb(0x60, accent.R, accent.G, accent.B));
        _view = new Grid { Width = _width, Height = _height, HorizontalAlignment = HorizontalAlignment.Left };
        _view.Children.Add(picture);
        _view.Children.Add(_overlay);
        _view.Children.Add(_shimmer);
        _view.Children.Add(new System.Windows.Shapes.Rectangle { Stroke = new SolidColorBrush(accent), StrokeThickness = 2, IsHitTestVisible = false });

        _status.Foreground = _colors.Muted;
        _source = ToolButton("✨ Detecting…", "Source language");
        _target = ToolButton($"{settings.TargetLanguage} ▾", "Target language");
        _toggle = ToolButton("Show original", "Switches between the original text and the translation");
        var copy = ToolButton("Copy", "Copies the translation (Ctrl+C)");
        var close = ToolButton("✕", "Close (Esc)");
        AutomationProperties.SetName(close, "Close");
        _source.Click += (_, _) => OpenPicker(_source, withDetect: true, l => { _sourceOverride = l == Languages.Detect ? null : l; _ = Translate(); });
        _target.Click += (_, _) => OpenPicker(_target, withDetect: false, l => { _settings.UseTarget(l); _ = Translate(); });
        _toggle.Click += (_, _) => ToggleOriginal();
        copy.Click += (_, _) => Copy();
        close.Click += (_, _) => Close();
        var arrow = new TextBlock { Text = "→", Foreground = _colors.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) };
        var bar = new Border
        {
            Background = _colors.Background,
            BorderBrush = _colors.Border, // visible on dark screens too
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 6, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _source, arrow, _target, _toggle, copy, close, _status } },
        };
        var root = new StackPanel();
        root.Children.Add(_barAbove ? bar : _view);
        root.Children.Add(_barAbove ? _view : bar);
        Content = root;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Move(); // land on the snip's monitor first, so WPF uses that monitor's DPI
            FitToRegion();
        };
        DpiChanged += (_, _) => FitToRegion();
        SizeChanged += (_, _) => Move();
        Loaded += async (_, _) => { Activate(); await Run(); };
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_pickerOpen && !_closing) Close(); };
        PreviewKeyDown += (_, e) =>
        {
            if (_pickerOpen) return; // its search box gets the keys
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { Copy(); e.Handled = true; }
        };
        Closed += (_, _) => _cts.Cancel();
    }

    double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    void FitToRegion() => _view.LayoutTransform = new ScaleTransform(1 / Scale, 1 / Scale);

    // Keeps the snip exactly where it was taken; the toolbar sits below it (above it near the bottom of the screen).
    void Move()
    {
        if (_hwnd == 0) return;
        var y = _region.Y;
        if (_barAbove && ActualHeight > 0) y -= (int)Math.Round(ActualHeight * Scale) - _height; // window height minus the snip = toolbar
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, _region.X, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    async Task Run()
    {
        SetBusy("Reading text…");
        try
        {
            var engine = await _ocr;
            _lines = await Task.Run(() => engine.Read(_png));
        }
        catch (Exception e) // e.g. OCR model files missing: show it instead of crashing the tray app
        {
            SetError($"Couldn't read the text: {e.Message}");
            return;
        }
        if (_lines.Count == 0) { SetError("No text found in the snip."); return; }
        await Translate();
    }

    async Task Translate()
    {
        if (_lines.Count == 0) return;
        _target.Content = $"{_settings.TargetLanguage} ▾";
        var key = $"{_sourceOverride}>{_settings.TargetLanguage}";
        if (_cache.TryGetValue(key, out var cached)) { Display(cached); return; }
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy("Translating…");
        try
        {
            var apiKey = _settings.ApiKey ?? throw new TranslatorException(_settings.ApiKeyProtected is null
                ? "Your Groq key is missing. Add it in the panel (tray icon)."
                : "Windows couldn't unlock your saved Groq key. Try again in a moment.");
            var result = await _translator.TranslateAsync([.. _lines.Select(l => l.Text)], _settings.TargetLanguage, _sourceOverride, apiKey, _settings.Model, ct,
                onWait: text => { if (!ct.IsCancellationRequested) _status.Text = text; });
            _cache[key] = result;
            if (!ct.IsCancellationRequested) Display(result);
        }
        catch (TranslatorException e) { if (!ct.IsCancellationRequested) SetError(e.Message); }
        catch (OperationCanceledException) { } // replaced by a newer request, or the window closed
    }

    void Display(Translation t)
    {
        _shown = t;
        StopBusy();
        _status.Text = "";
        _source.Content = $"✨ {_sourceOverride ?? (t.SourceLanguage.Length > 0 ? t.SourceLanguage : "Detected")} ▾";
        _overlay.Children.Clear();
        foreach (var group in t.Groups) _overlay.Children.Add(Paint(group));
        _overlay.Visibility = Visibility.Visible;
        _toggle.Content = "Show original";
    }

    // One block over the original lines: their background color, the translation in the largest font that fits.
    UIElement Paint(TranslatedGroup group)
    {
        var members = group.Ids.Select(id => _lines[id - 1]).ToList();
        var box = Layout.Union(members.Select(l => l.Box)); // OCR boxes already include a margin around the glyphs
        var vertical = members.All(l => l.IsVertical);
        if (vertical)
        {
            // Manga: a horizontal translation needs more room than the narrow columns; widen around their center.
            var wide = Math.Min(Math.Max(box.Width, box.Height * 0.55f), _width);
            box = new Drawing.RectangleF(Math.Clamp(box.X + box.Width / 2 - wide / 2, 0, _width - wide), box.Y, wide, box.Height);
        }
        box.Intersect(new Drawing.RectangleF(0, 0, _width, _height));
        var inside = box;
        inside.Inflate(-2, -2); // sample just inside the box: the bubble or panel behind the text, not its surroundings
        var background = Layout.Median(Ring(inside.Width > 2 && inside.Height > 2 ? inside : box));
        var lineSize = members.Min(l => l.IsVertical ? l.Box.Width : l.Box.Height);
        var textWidth = Math.Max(box.Width - 4, 1);
        var min = MinFont * _textScale;
        var (size, height) = Layout.FitFont(s => TextHeight(group.Text, s, textWidth), box.Height, min, Math.Max(min, lineSize * 0.7 * _textScale));
        var block = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(background.R, background.G, background.B)),
            Width = box.Width,
            Height = Math.Max(box.Height, height), // grows down when even the smallest font does not fit
            CornerRadius = new CornerRadius(2),
            Child = new TextBlock
            {
                Text = group.Text,
                FontFamily = _font,
                FontSize = size,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = vertical ? TextAlignment.Center : TextAlignment.Left,
                Foreground = Layout.IsDark(background) ? Brushes.White : Brushes.Black,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0),
            },
        };
        Canvas.SetLeft(block, box.X);
        Canvas.SetTop(block, box.Y);
        return block;
    }

    // Measured with a TextBlock like the one drawn, so line breaks (even inside long words) match. 2 px of slack:
    // the largest size that fits exactly can still wrap once layout rounding shaves a pixel off the real block.
    double TextHeight(string text, double size, double width)
    {
        var probe = new TextBlock { Text = text, FontFamily = _font, FontSize = size, TextWrapping = TextWrapping.Wrap };
        probe.Measure(new Size(Math.Max(width - 2, 1), double.PositiveInfinity));
        return probe.DesiredSize.Height;
    }

    // Pixels just around a text box, used to guess its background color.
    List<(byte R, byte G, byte B)> Ring(Drawing.RectangleF r)
    {
        var found = new List<(byte R, byte G, byte B)>();
        void Add(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _width || y >= _height) return;
            var i = (y * _width + x) * 4;
            found.Add((_pixels[i + 2], _pixels[i + 1], _pixels[i]));
        }
        int left = (int)r.Left, top = (int)r.Top, right = (int)r.Right - 1, bottom = (int)r.Bottom - 1;
        for (var x = left; x <= right; x += 2) { Add(x, top); Add(x, bottom); }
        for (var y = top; y <= bottom; y += 2) { Add(left, y); Add(right, y); }
        return found;
    }

    void SetBusy(string text)
    {
        _status.Text = text;
        _status.Foreground = _colors.Muted;
        _shimmer.Visibility = Visibility.Visible;
        _shimmer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 0.7, TimeSpan.FromMilliseconds(650)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }

    void StopBusy()
    {
        _shimmer.BeginAnimation(OpacityProperty, null);
        _shimmer.Visibility = Visibility.Collapsed;
    }

    void SetError(string text)
    {
        StopBusy();
        _status.Text = text;
        _status.Foreground = _colors.Error;
    }

    void ToggleOriginal()
    {
        if (_shown is null) return;
        var showOriginal = _overlay.Visibility == Visibility.Visible;
        _overlay.Visibility = showOriginal ? Visibility.Hidden : Visibility.Visible;
        _toggle.Content = showOriginal ? "Show translation" : "Show original";
    }

    void Copy()
    {
        if (_shown is null) return;
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, _shown.Groups.Select(g => g.Text)));
            _status.Foreground = _colors.Muted;
            _status.Text = "Copied ✓";
        }
        catch (System.Runtime.InteropServices.COMException) { SetError("Couldn't copy: the clipboard is busy. Try again."); }
    }

    void OpenPicker(Button anchor, bool withDetect, Action<string> picked)
    {
        _pickerOpen = true;
        LanguagePicker.Show(anchor, _settings.Recent, withDetect, picked, closed: () =>
        {
            _pickerOpen = false;
            if (!IsActive && !_closing) Close(); // the user clicked outside the app while the list was open
        });
    }

    Button ToolButton(string text, string help)
    {
        var button = new Button
        {
            Content = text,
            Template = FlatButton,
            Foreground = _colors.Text,
            Background = Brushes.Transparent,
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(1, 0, 1, 0),
            FontSize = 13,
            Cursor = Cursors.Hand,
            ToolTip = help,
        };
        AutomationProperties.SetHelpText(button, help);
        return button;
    }
}
