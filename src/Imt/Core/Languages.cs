using System.Globalization;
using System.Text;

namespace Imt.Core;

public static class Languages
{
    public const string Detect = "Detect language";

    // Spanish names used by earlier versions -> English names. Old settings files are migrated with it.
    static readonly Dictionary<string, string> FromSpanish = new()
    {
        ["Afrikáans"] = "Afrikaans", ["Albanés"] = "Albanian", ["Alemán"] = "German", ["Amárico"] = "Amharic", ["Árabe"] = "Arabic",
        ["Armenio"] = "Armenian", ["Azerí"] = "Azerbaijani", ["Bengalí"] = "Bengali", ["Bielorruso"] = "Belarusian", ["Birmano"] = "Burmese",
        ["Bosnio"] = "Bosnian", ["Búlgaro"] = "Bulgarian", ["Cantonés"] = "Cantonese", ["Catalán"] = "Catalan",
        ["Checo"] = "Czech", ["Chino simplificado"] = "Chinese (Simplified)", ["Chino tradicional"] = "Chinese (Traditional)", ["Cingalés"] = "Sinhala",
        ["Coreano"] = "Korean", ["Croata"] = "Croatian", ["Danés"] = "Danish", ["Eslovaco"] = "Slovak", ["Esloveno"] = "Slovenian",
        ["Español"] = "Spanish", ["Esperanto"] = "Esperanto", ["Estonio"] = "Estonian", ["Euskera"] = "Basque", ["Filipino"] = "Filipino",
        ["Finlandés"] = "Finnish", ["Francés"] = "French", ["Galés"] = "Welsh", ["Gallego"] = "Galician", ["Georgiano"] = "Georgian",
        ["Griego"] = "Greek", ["Guaraní"] = "Guarani", ["Guyaratí"] = "Gujarati", ["Hebreo"] = "Hebrew", ["Hindi"] = "Hindi",
        ["Húngaro"] = "Hungarian", ["Indonesio"] = "Indonesian", ["Inglés"] = "English", ["Irlandés"] = "Irish", ["Islandés"] = "Icelandic",
        ["Italiano"] = "Italian", ["Japonés"] = "Japanese", ["Jemer"] = "Khmer", ["Kannada"] = "Kannada", ["Kazajo"] = "Kazakh",
        ["Kirguís"] = "Kyrgyz", ["Lao"] = "Lao", ["Latín"] = "Latin", ["Letón"] = "Latvian", ["Lituano"] = "Lithuanian",
        ["Macedonio"] = "Macedonian", ["Malayalam"] = "Malayalam", ["Malayo"] = "Malay", ["Maltés"] = "Maltese", ["Maorí"] = "Maori",
        ["Maratí"] = "Marathi", ["Mongol"] = "Mongolian", ["Náhuatl"] = "Nahuatl", ["Neerlandés"] = "Dutch", ["Nepalí"] = "Nepali",
        ["Noruego"] = "Norwegian", ["Panyabí"] = "Punjabi", ["Persa"] = "Persian", ["Polaco"] = "Polish", ["Portugués"] = "Portuguese",
        ["Quechua"] = "Quechua", ["Rumano"] = "Romanian", ["Ruso"] = "Russian", ["Serbio"] = "Serbian", ["Suajili"] = "Swahili",
        ["Sueco"] = "Swedish", ["Tailandés"] = "Thai", ["Tamil"] = "Tamil", ["Tártaro"] = "Tatar", ["Telugu"] = "Telugu",
        ["Tibetano"] = "Tibetan", ["Turco"] = "Turkish", ["Ucraniano"] = "Ukrainian", ["Urdu"] = "Urdu", ["Uzbeko"] = "Uzbek",
        ["Vietnamita"] = "Vietnamese", ["Yidis"] = "Yiddish", ["Yoruba"] = "Yoruba", ["Zulú"] = "Zulu",
    };

    /// English names, shown in the app and sent to the model as they are.
    public static readonly string[] All = FromSpanish.Values.Order(StringComparer.OrdinalIgnoreCase).ToArray();

    /// Written Cantonese uses its own characters; the model gets that hint.
    public static string ForModel(string language) =>
        language == "Cantonese" ? "Cantonese (written in Traditional Chinese characters)" : language;

    /// Settings saved by earlier versions hold Spanish names.
    public static string Migrate(string language) => FromSpanish.GetValueOrDefault(language, language);

    /// Default target for new users: the Windows display language when the app supports it, otherwise English.
    public static string FromWindows()
    {
        var culture = CultureInfo.CurrentUICulture;
        var name = (culture.IsNeutralCulture ? culture : culture.Parent).EnglishName; // es-MX -> Spanish, zh-CN -> Chinese (Simplified)
        return All.Contains(name) ? name : "English";
    }

    /// Accent- and case-insensitive, so "japa" finds "Japanese".
    public static bool Matches(string language, string query) => Fold(language).Contains(Fold(query.Trim()));

    static string Fold(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
}
