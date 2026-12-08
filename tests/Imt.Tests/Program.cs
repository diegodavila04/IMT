using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Imt.Core;

// Usage: Imt.Tests [phase0 folder] [--groq]   (--groq makes real calls; needs GROQ_API_KEY)
Console.OutputEncoding = Encoding.UTF8;
var failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}");
    if (!ok) failures++;
}
static bool ThrowsTranslatorError(Action action)
{
    try { action(); return false; }
    catch (TranslatorException) { return true; }
}

// Shortcut parsing
Check(Hotkeys.Parse("Win+Shift+Q") == (Hotkeys.Win | Hotkeys.Shift, 'Q'), "shortcut Win+Shift+Q");
Check(Hotkeys.Parse("ctrl + alt + f5") == (Hotkeys.Ctrl | Hotkeys.Alt, 0x74u), "shortcut with F5, lowercase and spaces");
Check(Hotkeys.Parse("Q") is null && Hotkeys.Parse("Win+Shift") is null && Hotkeys.Parse("Win+Q+W") is null && Hotkeys.Parse("Win+F99") is null, "invalid shortcuts are rejected");

// Reading order
OcrLine[] manga = [new("早く逃げろ!", new RectangleF(60, 40, 30, 200)), new("やばいもう時間がない!", new RectangleF(110, 40, 30, 300))];
var bubble = ReadingOrder.Sort(manga);
Check(bubble.Count == 1 && bubble[0].Text == "やばいもう時間がない!早く逃げろ!", "vertical manga: columns of one bubble are joined, right to left");
OcrLine[] twoBubbles = [new("早く逃げろ!", new RectangleF(10, 40, 30, 200)), new("やばいもう時間がない!", new RectangleF(300, 40, 30, 300))];
Check(ReadingOrder.Sort(twoBubbles).Count == 2, "vertical manga: separate bubbles are not joined");
OcrLine[] rows = [new("B", new RectangleF(200, 10, 50, 20)), new("C", new RectangleF(10, 50, 50, 20)), new("A", new RectangleF(10, 12, 50, 20))];
Check(string.Concat(ReadingOrder.Sort(rows).Select(l => l.Text)) == "ABC", "horizontal text: by rows, left to right");

// Fitting the translation into the original box (fake measurer: 30 chars in a 100 px wide, 40 px tall box)
static double FakeHeight(int chars, double size) => size * 1.2 * Math.Ceiling(chars * size * 0.5 / 100);
var fit = Layout.FitFont(s => FakeHeight(30, s), 40, 10, 30);
Check(fit.Size > 10 && fit.Height <= 40, $"the font shrinks to fit the box (size {fit.Size:F1})");
var tooLong = Layout.FitFont(s => FakeHeight(500, s), 40, 10, 30);
Check(tooLong.Size == 10 && tooLong.Height > 40, "if not even the minimum font fits, the block grows");
Check(Layout.Median([(250, 250, 250), (0, 0, 0), (252, 252, 252)]) == (250, 250, 250), "background color = median (ignores the text pixels)");
Check(Layout.IsDark((32, 44, 51)) && !Layout.IsDark((239, 231, 222)), "dark background -> white text; light background -> black text");

// Groq response validation (trust boundary)
static string Envelope(string content) => JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
var good = Translator.Parse(Envelope("""{"source_language":"Japanese","groups":[{"ids":[1,2],"text":"There's no time left!"},{"ids":[3],"text":"Cancel"}]}"""), 3);
Check(good.SourceLanguage == "Japanese" && good.Groups.Count == 2 && good.Groups[0].Ids.SequenceEqual([1, 2]), "valid Groq answer");
var messy = Translator.Parse(Envelope("""{"source_language":"English","groups":[{"ids":[1,99],"text":"a"},{"ids":[1],"text":"repeated"},{"ids":["2"],"text":"b"},{"text":"no ids"}]}"""), 2);
Check(messy.Groups.Count == 2 && messy.Groups[0].Ids.SequenceEqual([1]) && messy.Groups[1].Ids.SequenceEqual([2]), "unknown or repeated ids are dropped");
Check(ThrowsTranslatorError(() => Translator.Parse(Envelope("this is not JSON"), 2))
      && ThrowsTranslatorError(() => Translator.Parse("{}", 2))
      && ThrowsTranslatorError(() => Translator.Parse(Envelope("""{"groups":[]}"""), 2)), "broken answer -> clear message for the user");

// Language list
Check(Languages.Matches("Japanese", " JAPA ") && Languages.Matches("Chinese (Traditional)", "tradítional") && !Languages.Matches("English", "chinese"), "language search ignores case and accents");
Check(Languages.All.Contains("Spanish") && Languages.All.Contains("Cantonese") && Languages.All.Length == Languages.All.Distinct().Count(), "language list without duplicates");
Check(Languages.ForModel("Cantonese").StartsWith("Cantonese (written") && Languages.ForModel("English") == "English", "Cantonese gets a hint for the model; other names go as they are");
Check(Languages.Migrate("Inglés") == "English" && Languages.Migrate("Chino tradicional") == "Chinese (Traditional)" && Languages.Migrate("Japanese") == "Japanese", "Spanish names from old settings are migrated");
string FromWindowsAs(string culture)
{
    var saved = CultureInfo.CurrentUICulture;
    CultureInfo.CurrentUICulture = new CultureInfo(culture);
    try { return Languages.FromWindows(); }
    finally { CultureInfo.CurrentUICulture = saved; }
}
Check(FromWindowsAs("es-MX") == "Spanish" && FromWindowsAs("zh-TW") == "Chinese (Traditional)" && FromWindowsAs("haw-US") == "English", "default target = Windows language, or English");

// OCR on the phase 0 reference images
var phase0 = args.FirstOrDefault(a => !a.StartsWith("--")) ?? FindPhase0();
using var ocr = new OcrEngine(Path.Combine(AppContext.BaseDirectory, "models"));

// phase0 sits at the repository root, a few folders above the build output.
static string FindPhase0()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (Directory.Exists(Path.Combine(dir.FullName, "phase0", "test-images"))) return Path.Combine(dir.FullName, "phase0");
    throw new DirectoryNotFoundException("phase0 folder not found: pass its path as the first argument.");
}
List<OcrLine> Read(string id) => ocr.Read(File.ReadAllBytes(Path.Combine(phase0, "test-images", id + ".png")));
string Text(string id) => string.Concat(Read(id).Select(l => l.Text));
Read("01_zh_hans_web"); // warm-up
var images = Directory.GetFiles(Path.Combine(phase0, "test-images"), "*.png").Select(f => Path.GetFileNameWithoutExtension(f)!).ToArray();
var clock = Stopwatch.StartNew();
foreach (var id in images) Read(id);
Console.WriteLine($"      (average read: {clock.ElapsedMilliseconds / images.Length} ms per snip, {images.Length} images)");
Check(Text("01_zh_hans_web").Contains("请重新启动应用程序"), "OCR Chinese (Simplified)");
Check(Text("03_zh_hant_game").Contains("獲得經驗值"), "OCR Chinese (Traditional) without mixing in Simplified");
Check(Text("05_ja_ui").Contains("パスワードを確認"), "OCR Japanese");
var vertical = Read("06_ja_vertical_manga");
Check(vertical.Count == 1 && vertical[0].Text.StartsWith("やばい") && vertical[0].Text.Contains("逃げろ"), "OCR vertical manga: one bubble, right to left");
var spanish = Text("08_es_chat");
Check(spanish.Contains("niño") && spanish.Contains("¿te parece"), "OCR Spanish with ñ and ¿ (re-read with the Latin model)");
Check(Text("07_en_game").Contains("lowkey insane"), "OCR English");

// Real translations, only when asked (each uses 1 of the 1,000 free daily requests)
if (args.Contains("--groq"))
{
    var key = Environment.GetEnvironmentVariable("GROQ_API_KEY");
    if (key is null) Check(false, "GROQ_API_KEY is missing for the Groq test");
    else
    {
        var lines = Read("05_ja_ui").Select(l => l.Text).ToList();
        clock.Restart();
        var t = await new Translator(new HttpClient()).TranslateAsync(lines, "Spanish", null, key, Translator.DefaultModel, CancellationToken.None);
        Console.WriteLine($"      Groq: {clock.ElapsedMilliseconds} ms | {t.SourceLanguage} | {string.Join(" / ", t.Groups.Select(g => g.Text))}");
        Check(t.SourceLanguage == "Japanese" && t.Groups.SelectMany(g => g.Ids).Order().SequenceEqual(Enumerable.Range(1, lines.Count)), "real Groq translation covers every line and names the source in English");
        // Regression: Chinese -> English used to come back in Spanish.
        var game = Read("03_zh_hant_game").Select(l => l.Text).ToList();
        var english = string.Join(" ", (await new Translator(new HttpClient()).TranslateAsync(game, "English", null, key, Translator.DefaultModel, CancellationToken.None)).Groups.Select(g => g.Text));
        Console.WriteLine($"      Groq (Chinese (Traditional) -> English): {english}");
        Check(Regex.IsMatch(english, @"\b(the|you|this|game|story)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(english, "[¿¡ñáéíóú]"), "target English from Chinese comes back in English (not Spanish)");
    }
}

Console.WriteLine(failures == 0 ? "\nAll tests passed." : $"\n{failures} test(s) failed.");
return failures == 0 ? 0 : 1;
