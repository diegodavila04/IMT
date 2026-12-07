using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Imt.Core;

namespace Imt;

/// The app's panel: turn it on or off, general settings, the look of the translation, and the Groq connection.
sealed class MainWindow : Window
{
    static readonly (string Name, string Hex)[] Accents =
        [("Azul", "#8AB4F8"), ("Verde", "#81C995"), ("Morado", "#C58AF9"), ("Naranja", "#FCAD70"), ("Rosa", "#FF8BCB"), ("Blanco", "#FFFFFF")];
    static readonly Brush Ok = new SolidColorBrush(Color.FromRgb(0x18, 0x80, 0x38));
    static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(0xB0, 0x60, 0x00));
    static readonly Brush Bad = new SolidColorBrush(Color.FromRgb(0xC5, 0x22, 0x1F));
    static readonly Brush HintGray = new SolidColorBrush(Color.FromRgb(0x5F, 0x63, 0x68)); // 6:1 contrast on white

    readonly Settings _settings;
    readonly TextBlock _status = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    readonly Button _snip = new() { Content = "Traducir ahora", Padding = new Thickness(12, 5, 12, 5) };
    readonly Button _pause = new() { MinWidth = 100, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };

    public MainWindow(Settings settings)
    {
        _settings = settings;
        Title = "Instant Multilingual Translator";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // General
        var target = new ComboBox { ItemsSource = Languages.All, SelectedItem = settings.TargetLanguage };
        var hotkey = new TextBox { Text = settings.Hotkey };

        // Apariencia
        var theme = new ComboBox { ItemsSource = new[] { "Oscuro", "Claro" }, SelectedIndex = settings.LightBar ? 1 : 0 };
        var accent = new ComboBox();
        foreach (var (name, hex) in Accents)
        {
            var item = new ComboBoxItem
            {
                Tag = hex,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Swatch(hex), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) },
                        new TextBlock { Text = name },
                    },
                },
            };
            AutomationProperties.SetName(item, name);
            accent.Items.Add(item);
        }
        accent.SelectedIndex = Math.Max(0, Array.FindIndex(Accents, a => a.Hex.Equals(settings.Accent, StringComparison.OrdinalIgnoreCase)));
        var font = new ComboBox { ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Order().ToList(), SelectedItem = settings.TextFont };
        var size = new Slider { Minimum = 70, Maximum = 150, TickFrequency = 10, IsSnapToTickEnabled = true, Value = Math.Clamp(settings.TextScale, 0.7, 1.5) * 100 };
        var dim = new Slider { Minimum = 0, Maximum = 85, TickFrequency = 5, IsSnapToTickEnabled = true, Value = Math.Clamp(settings.DimOpacity, 0, 0.85) * 100 };
        var sizeValue = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right };
        var dimValue = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right };

        // Preview: a translated chat bubble inside the snip frame, and the toolbar.
        var sampleText = new TextBlock { Text = "¡Hola! Así se verá la traducción.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black };
        var frame = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xEF, 0xE7, 0xDE)),
            BorderThickness = new Thickness(2),
            Child = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(14), HorizontalAlignment = HorizontalAlignment.Left, Child = sampleText },
        };
        var barText = new TextBlock { Text = "✨ Japonés ▾   →   Español ▾     Ver original     Copiar     ✕", FontSize = 13 };
        var bar = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Child = barText };
        void Preview()
        {
            var colors = ResultWindow.BarColors(theme.SelectedIndex == 1);
            (bar.Background, bar.BorderBrush, barText.Foreground) = (colors.Background, colors.Border, colors.Text);
            frame.BorderBrush = Swatch((accent.SelectedItem as ComboBoxItem)?.Tag as string ?? Accents[0].Hex);
            sampleText.FontFamily = ResultWindow.TranslationFont(font.SelectedItem as string ?? settings.TextFont);
            sampleText.FontSize = 15 * size.Value / 100;
            sizeValue.Text = $"{size.Value:0}%";
            dimValue.Text = $"{dim.Value:0}%";
        }
        theme.SelectionChanged += (_, _) => Preview();
        accent.SelectionChanged += (_, _) => Preview();
        font.SelectionChanged += (_, _) => Preview();
        size.ValueChanged += (_, _) => Preview();
        dim.ValueChanged += (_, _) => Preview();

        // Groq
        var key = new PasswordBox();
        var model = new TextBox { Text = settings.Model };
        var keyHint = settings.ApiKeyProtected is null
            ? "Créala gratis en console.groq.com/keys y pégala aquí. Se guarda cifrada en tu PC."
            : "Ya hay una clave guardada (cifrada). Escribe otra solo si quieres cambiarla.";

        var tabs = new TabControl
        {
            Margin = new Thickness(16, 0, 16, 0),
            Items =
            {
                Tab("General",
                    Caption("_Idioma destino", target), target, Hint("También lo cambias desde la barra de cada traducción."),
                    Caption("_Atajo de teclado", hotkey), hotkey, Hint("Ejemplos: Win+Shift+Q, Ctrl+Alt+T.")),
                Tab("Apariencia",
                    Caption("_Tema de la barra", theme), theme,
                    Caption("_Color del marco", accent), accent,
                    Caption("_Fuente del texto traducido", font), font,
                    Caption("_Tamaño del texto traducido", size), WithValue(size, sizeValue),
                    Caption("_Oscurecer la pantalla al recortar", dim), WithValue(dim, dimValue),
                    Caption("Vista previa", null), frame, bar),
                Tab("Groq (IA)",
                    Caption("_Clave de API", key), key, Hint(keyHint),
                    Caption("_Modelo", model), model, Hint($"Recomendado: {Translator.DefaultModel}")),
            },
        };

        var message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 10, 16, 0) };
        var save = new Button { Content = "Guardar", IsDefault = true, MinWidth = 100, Padding = new Thickness(12, 5, 12, 5) };
        var quit = new Button { Content = "Cerrar la aplicación", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
        AutomationProperties.SetHelpText(quit, "Apaga el traductor por completo; se vuelve a abrir con el acceso directo.");
        save.Click += (_, _) =>
        {
            void Fail(string text) { message.Foreground = Bad; message.Text = text; }
            var shortcut = hotkey.Text.Trim();
            if (Hotkeys.Parse(shortcut) is null) { Fail("Atajo no válido. Ejemplos: Win+Shift+Q, Ctrl+Alt+T."); return; }
            if (shortcut != settings.Hotkey && !Program.TryRegisterHotkey(shortcut)) { Fail($"{shortcut} ya lo usa otra aplicación. Prueba otro."); return; }
            if (key.Password.Length > 0) settings.ApiKey = key.Password;
            settings.Hotkey = shortcut;
            settings.Model = string.IsNullOrWhiteSpace(model.Text) ? Translator.DefaultModel : model.Text.Trim();
            settings.LightBar = theme.SelectedIndex == 1;
            settings.Accent = (accent.SelectedItem as ComboBoxItem)?.Tag as string ?? settings.Accent;
            settings.TextFont = font.SelectedItem as string ?? settings.TextFont;
            settings.TextScale = size.Value / 100;
            settings.DimOpacity = dim.Value / 100;
            if (target.SelectedItem is string language && language != settings.TargetLanguage) settings.UseTarget(language);
            if (!settings.Save()) { Fail("No pude guardar los ajustes en tu carpeta de usuario."); return; }
            key.Clear();
            message.Foreground = Ok;
            message.Text = "Guardado ✓";
            RefreshStatus();
        };
        quit.Click += (_, _) => Application.Current.Shutdown();
        _snip.Click += (_, _) => { Close(); _ = Program.StartSnip(fromTray: true); };
        _pause.Click += (_, _) => { Program.SetPaused(!Program.Paused); RefreshStatus(); };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { _snip, _pause } };
        DockPanel.SetDock(actions, Dock.Right);
        var header = new DockPanel { Margin = new Thickness(16, 14, 16, 12) };
        header.Children.Add(actions);
        header.Children.Add(new StackPanel { Children = { new TextBlock { Text = "Instant Multilingual Translator", FontSize = 18, FontWeight = FontWeights.SemiBold }, _status } });
        Content = new StackPanel
        {
            Children =
            {
                header,
                tabs,
                message,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 10, 16, 0), Children = { save, quit } },
                Hint("Si cierras esta ventana, el traductor sigue funcionando en la bandeja (icono 文).", new Thickness(16, 8, 16, 14)),
            },
        };
        Loaded += (_, _) =>
        {
            RefreshStatus();
            Preview();
            if (settings.ApiKey is null) { tabs.SelectedIndex = 2; key.Focus(); }
        };
        // Tabs differ in height: when the panel grows, keep it above the taskbar.
        // shortcut: uses the primary monitor's work area; enough while the panel opens centered on the main screen.
        SizeChanged += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        };
    }

    void RefreshStatus()
    {
        (_status.Text, _status.Foreground) =
            Program.Paused ? ("⏸ En pausa: el atajo está apagado y el lector de texto no ocupa memoria.", Warn)
            : _settings.ApiKey is null ? ("⚠ Falta tu clave de Groq: pégala en la pestaña Groq (IA) y pulsa Guardar.", Bad)
            : !Program.HotkeyActive ? ($"⚠ {_settings.Hotkey} lo usa otra aplicación: cambia el atajo en General.", Bad)
            : ($"● Activo: usa {_settings.Hotkey} para traducir una parte de la pantalla.", Ok);
        _pause.Content = Program.Paused ? "Reanudar" : "Pausar";
        _snip.IsEnabled = !Program.Paused;
    }

    static TabItem Tab(string header, params UIElement[] children)
    {
        var panel = new StackPanel { Margin = new Thickness(12, 4, 12, 12) };
        foreach (var child in children) panel.Children.Add(child);
        return new TabItem { Header = header, Content = panel };
    }

    static Label Caption(string text, UIElement? target) => new() { Content = text, Target = target, Padding = new Thickness(0, 10, 0, 2) };

    static TextBlock Hint(string text, Thickness? margin = null) =>
        new() { Text = text, Foreground = HintGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = margin ?? new Thickness(0, 2, 0, 0) };

    static DockPanel WithValue(Slider slider, TextBlock value)
    {
        DockPanel.SetDock(value, Dock.Right);
        return new DockPanel { Children = { value, slider } };
    }

    static SolidColorBrush Swatch(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
}
