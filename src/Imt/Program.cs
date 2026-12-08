using System.Windows;
using System.Windows.Interop;
using Imt.Core;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Imt;

/// Tray app: a global shortcut opens the snip screen, the snip opens the translation window; the panel holds the settings.
static class Program
{
    const int HotkeyId = 1;
    static readonly Translator Translator = new(new HttpClient { Timeout = TimeSpan.FromSeconds(20) });
    static Settings _settings = null!;
    static Task<OcrEngine>? _ocr; // null while paused
    static HwndSource _hotkeyWindow = null!;
    static WinForms.NotifyIcon _tray = null!;
    static List<SnipWindow>? _snips;
    static ResultWindow? _result;
    static MainWindow? _panel;
    static string _lastError = "";
    static readonly string ErrorLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IMT", "errors.log");

    /// Paused: the shortcut is off and the OCR models are out of memory until resumed from the panel.
    public static bool Paused => _ocr is null;
    public static bool HotkeyActive { get; private set; }

    [STAThread]
    static void Main(string[] args)
    {
        using var single = new Mutex(true, @"Local\IMT.InstantMultilingualTranslator", out var first);
        using var showPanel = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\IMT.InstantMultilingualTranslator.ShowPanel");
        if (!first)
        {
            // Already running (e.g. the shortcut was opened again): ask that copy to show its panel.
            Native.AllowSetForegroundWindow(Native.ASFW_ANY);
            showPanel.Set();
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) =>
        {
            // A tray app that dies silently loses the shortcut: log it, report it and keep running.
            _lastError = e.Exception.ToString();
            Log(_lastError);
            _tray?.ShowBalloonTip(5000, "Something went wrong (click for details)", e.Exception.Message, WinForms.ToolTipIcon.Error);
            e.Handled = true;
        };
        _settings = Settings.Load();
        _ocr = LoadOcr();
        _hotkeyWindow = new HwndSource(new HwndSourceParameters("IMT hotkey") { ParentWindow = Native.HWND_MESSAGE });
        _hotkeyWindow.AddHook(OnMessage);
        _tray = CreateTray(app);
        var hotkeyOk = TryRegisterHotkey(_settings.Hotkey);
        if (!hotkeyOk)
            _tray.ShowBalloonTip(6000, "Shortcut in use", $"Another app already uses {_settings.Hotkey}. Choose another one in the panel.", WinForms.ToolTipIcon.Warning);

        ThreadPool.RegisterWaitForSingleObject(showPanel, (_, _) => app.Dispatcher.BeginInvoke(OpenPanel), null, Timeout.Infinite, executeOnlyOnce: false);
        if (_settings.ApiKey is null) app.Dispatcher.BeginInvoke(OpenPanel); // nothing works without the key: ask for it
        else if (hotkeyOk && !args.Contains(AutoStart.TrayArg)) // opened by hand: make it clear the app started; at sign-in stay quiet
            _tray.ShowBalloonTip(5000, "Instant Multilingual Translator is running", $"Press {_settings.Hotkey} to translate part of the screen. Right-click the 文 icon next to the clock to open the panel.", WinForms.ToolTipIcon.Info);
        app.Run();
        _tray.Dispose();
    }

    /// Appends to errors.log, so problems the user only sees for a moment can be diagnosed later.
    public static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ErrorLog)!);
            File.AppendAllText(ErrorLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // logging must never fail a second time
    }

    static Task<OcrEngine> LoadOcr() =>
        Task.Run(() => new OcrEngine(Path.Combine(AppContext.BaseDirectory, "models"))); // load now so the first snip is fast

    public static void SetPaused(bool paused)
    {
        if (paused == Paused) return;
        if (paused)
        {
            _result?.Close();
            Native.UnregisterHotKey(_hotkeyWindow.Handle, HotkeyId);
            HotkeyActive = false;
            var loaded = _ocr!;
            _ocr = null;
            _ = loaded.ContinueWith(t => t.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion); // frees the OCR models (~50 MB)
        }
        else
        {
            _ocr = LoadOcr();
            TryRegisterHotkey(_settings.Hotkey);
        }
        _tray.Text = paused ? "Instant Multilingual Translator (paused)" : "Instant Multilingual Translator";
    }

    static nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && wParam == HotkeyId)
        {
            handled = true;
            _ = StartSnip(fromTray: false);
        }
        return 0;
    }

    /// Registers `text` as the global shortcut; on failure the previous one stays active.
    /// While paused it only checks that the shortcut is free: resuming registers it.
    public static bool TryRegisterHotkey(string text)
    {
        if (Hotkeys.Parse(text) is not { } wanted) return false;
        var hwnd = _hotkeyWindow.Handle;
        Native.UnregisterHotKey(hwnd, HotkeyId);
        if (Native.RegisterHotKey(hwnd, HotkeyId, wanted.Mods | Hotkeys.NoRepeat, wanted.Key))
        {
            if (Paused) Native.UnregisterHotKey(hwnd, HotkeyId);
            HotkeyActive = !Paused;
            return true;
        }
        HotkeyActive = !Paused && Hotkeys.Parse(_settings.Hotkey) is { } old && Native.RegisterHotKey(hwnd, HotkeyId, old.Mods | Hotkeys.NoRepeat, old.Key);
        return false;
    }

    public static async Task StartSnip(bool fromTray)
    {
        if (Paused) { OpenPanel(); return; } // the panel is where it can be resumed
        if (_snips is not null) return; // already snipping
        _result?.Close();
        await Task.Delay(fromTray ? 250 : 60); // let the menu, the panel or the previous result vanish before the screenshot
        _snips = [.. ScreenCapture.CaptureAll().Select(shot => new SnipWindow(shot, _settings, OnSnipped))];
        foreach (var window in _snips) window.Show();
    }

    static void OnSnipped(SnipWindow source, Drawing.Rectangle? selection)
    {
        if (_snips is not { } windows) return;
        _snips = null;
        Drawing.Bitmap? crop = null;
        if (selection is { } sel)
        {
            var b = source.Shot.Bounds;
            crop = source.Shot.Image.Clone(new Drawing.Rectangle(sel.X - b.X, sel.Y - b.Y, sel.Width, sel.Height), source.Shot.Image.PixelFormat);
        }
        foreach (var window in windows)
        {
            window.Close();
            window.Shot.Dispose();
        }
        if (crop is null || selection is not { } region || _ocr is not { } ocr) { crop?.Dispose(); return; }

        using (crop)
        {
            var result = new ResultWindow(crop, region, WinForms.Screen.FromRectangle(region).WorkingArea, _settings, ocr, Translator);
            result.Closed += (_, _) => { if (_result == result) _result = null; };
            _result = result;
            result.Show();
        }
    }

    public static void OpenPanel()
    {
        if (_panel is { } open)
        {
            open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        _panel = new MainWindow(_settings);
        _panel.Closed += (_, _) => _panel = null;
        _panel.Show();
        _panel.Activate();
    }

    static WinForms.NotifyIcon CreateTray(Application app)
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Open panel", null, (_, _) => OpenPanel());
        menu.Items.Add("Translate part of the screen", null, (_, _) => _ = StartSnip(fromTray: true));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => app.Shutdown());
        var tray = new WinForms.NotifyIcon
        {
            Icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!), // app.ico, embedded in the .exe
            Text = "Instant Multilingual Translator",
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) _ = StartSnip(fromTray: true); };
        // The notification cuts long errors: clicking it shows the whole text (also saved in errors.log).
        tray.BalloonTipClicked += (_, _) =>
        {
            if (_lastError.Length == 0) return;
            MessageBox.Show($"{_lastError}\n\nAlso saved in:\n{ErrorLog}", "Instant Multilingual Translator: error details", MessageBoxButton.OK, MessageBoxImage.Error);
            _lastError = "";
        };
        return tray;
    }
}
