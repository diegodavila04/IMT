using System.Globalization;
using System.Text;

namespace Imt.Core;

public static class Languages
{
    public const string Detect = "Detectar idioma";

    // Shown in Spanish, sent to the model in English: with Spanish names (e.g. "Inglés") the model
    // sometimes answered in Spanish when translating from Chinese.
    static readonly Dictionary<string, string> English = new()
    {
        ["Afrikáans"] = "Afrikaans", ["Albanés"] = "Albanian", ["Alemán"] = "German", ["Amárico"] = "Amharic", ["Árabe"] = "Arabic",
        ["Armenio"] = "Armenian", ["Azerí"] = "Azerbaijani", ["Bengalí"] = "Bengali", ["Bielorruso"] = "Belarusian", ["Birmano"] = "Burmese",
        ["Bosnio"] = "Bosnian", ["Búlgaro"] = "Bulgarian", ["Cantonés"] = "Cantonese (written in Traditional Chinese characters)", ["Catalán"] = "Catalan",
        ["Checo"] = "Czech", ["Chino simplificado"] = "Simplified Chinese", ["Chino tradicional"] = "Traditional Chinese", ["Cingalés"] = "Sinhala",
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

    /// Names in Spanish, sorted the Spanish way.
    public static readonly string[] All = English.Keys.Order(StringComparer.Create(new CultureInfo("es-ES"), CompareOptions.IgnoreNonSpace)).ToArray();

    /// The English name the model receives.
    public static string ForModel(string language) => English.GetValueOrDefault(language, language);

    /// Accent- and case-insensitive, so "japo" finds "Japonés".
    public static bool Matches(string language, string query) => Fold(language).Contains(Fold(query.Trim()));

    static string Fold(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
}
