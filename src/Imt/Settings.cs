using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using Imt.Core;

namespace Imt;

/// Saved in %AppData%\IMT\settings.json.
sealed class Settings
{
    public string Hotkey { get; set; } = "Win+Shift+Q";
    public string TargetLanguage { get; set; } = Languages.FromWindows();
    public List<string> Recent { get; set; } = ["English", "Spanish", "Japanese"];
    public string Model { get; set; } = Translator.DefaultModel;
    public string? ApiKeyProtected { get; set; }

    // Appearance (panel > Appearance)
    public bool LightBar { get; set; }
    public string Accent { get; set; } = "#8AB4F8";
    public string TextFont { get; set; } = "Segoe UI";
    public double TextScale { get; set; } = 1.0;  // size of the translated text, 0.7 - 1.5
    public double DimOpacity { get; set; } = 0.6; // how dark the snip screen gets, 0 - 0.85

    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IMT");
    static readonly string FilePath = Path.Combine(Dir, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        // The file can be briefly unreadable (e.g. right after signing in): retry before falling back to defaults.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(FilePath)) return new(); // first run
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
                settings.TargetLanguage = Languages.Migrate(settings.TargetLanguage); // earlier versions saved Spanish names
                settings.Recent = [.. settings.Recent.Select(Languages.Migrate).Distinct()];
                return settings;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                Program.Log($"Couldn't read {FilePath} (attempt {attempt}): {e.Message}");
                if (e is JsonException || attempt == 10) return new();
                Thread.Sleep(300);
            }
        }
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            ApiKeyProtected ??= SavedKey(); // never drop a saved key, e.g. when the file couldn't be read at startup
            var temp = FilePath + ".tmp"; // write, then rename: a crash never leaves a half-written file
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static string? SavedKey()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath))?.ApiKeyProtected; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// Encrypted with DPAPI: only this Windows user on this PC can read it. GROQ_API_KEY is a fallback for development.
    [JsonIgnore]
    public string? ApiKey
    {
        get
        {
            if (ApiKeyProtected is null) return Environment.GetEnvironmentVariable("GROQ_API_KEY");
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ApiKeyProtected), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) when (e is CryptographicException or FormatException)
            {
                Program.Log($"Windows couldn't decrypt the saved Groq key: {e.Message}");
                return null;
            }
        }
        set => ApiKeyProtected = string.IsNullOrWhiteSpace(value) ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
    }

    /// The file can be edited by hand: anything that is not a color falls back to the default blue.
    [JsonIgnore]
    public Color AccentColor
    {
        get
        {
            try { return (Color)ColorConverter.ConvertFromString(Accent ?? ""); }
            catch (Exception e) when (e is FormatException or NotSupportedException) { return Color.FromRgb(0x8A, 0xB4, 0xF8); }
        }
    }

    public void UseTarget(string language)
    {
        TargetLanguage = language;
        Recent.Remove(language);
        Recent.Insert(0, language);
        if (Recent.Count > 5) Recent.RemoveRange(5, Recent.Count - 5);
        Save();
    }
}
