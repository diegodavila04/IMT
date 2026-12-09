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
OcrLine[] splitAtComma = [new("哈哈好啊，", new RectangleF(31, 115, 76, 24)), new("七点见", new RectangleF(104, 112, 59, 28))];
var rejoined = ReadingOrder.Sort(splitAtComma);
Check(rejoined is [{ Text: "哈哈好啊，七点见" }] && rejoined[0].Box == RectangleF.FromLTRB(31, 112, 163, 140), "a line the OCR split at a comma is joined back, without a space");
OcrLine[] latinPieces = [new("Let's go eat", new RectangleF(10, 10, 90, 20)), new("hot pot", new RectangleF(103, 11, 50, 20))];
OcrLine[] menu = [new("File", new RectangleF(10, 10, 30, 20)), new("Edit", new RectangleF(60, 10, 30, 20))];
OcrLine[] titleAndBadge = [new("Settings", new RectangleF(10, 10, 120, 40)), new("v2", new RectangleF(133, 22, 20, 16))];
Check(ReadingOrder.Sort(latinPieces) is [{ Text: "Let's go eat hot pot" }] && ReadingOrder.Sort(menu).Count == 2 && ReadingOrder.Sort(titleAndBadge).Count == 2,
      "Latin pieces are joined with a space; menu items and text of another size stay apart");

// Fitting the translation into the original box (fake measurer: 30 chars in a 100 px wide, 40 px tall box)
static double FakeHeight(int chars, double size) => size * 1.2 * Math.Ceiling(chars * size * 0.5 / 100);
var fit = Layout.FitFont(s => FakeHeight(30, s), 40, 10, 30);
Check(fit.Size > 10 && fit.Height <= 40, $"the font shrinks to fit the box (size {fit.Size:F1})");
var tooLong = Layout.FitFont(s => FakeHeight(500, s), 40, 10, 30);
Check(tooLong.Size == 10 && tooLong.Height > 40, "if not even the minimum font fits, the block grows");
// Placing the blocks together (fake measurer: characters 0.5 x size wide, lines 1.2 x size tall)
static SizeF FakeText(int chars, double size, double width)
{
    var perLine = Math.Max(1, Math.Floor(width / (size * 0.5)));
    return new SizeF((float)(Math.Min(chars, perLine) * size * 0.5), (float)(Math.Ceiling(chars / perLine) * size * 1.2));
}
static bool Overlaps(RectangleF a, RectangleF b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
static List<Layout.Placed> Place(RectangleF[] boxes, int[] chars, float right) =>
    Layout.Arrange(boxes, [.. boxes.Select(_ => 14.0)], 10, right, (i, size, width) => FakeText(chars[i], size, width));
// Tight lines: the OCR boxes overlap by 6 px, and the middle translation needs two lines
var tight = Place([new(0, 0, 200, 24), new(0, 18, 200, 24), new(0, 36, 200, 24)], [20, 80, 20], 200);
Check(!Overlaps(tight[0].Box, tight[1].Box) && !Overlaps(tight[1].Box, tight[2].Box) && !Overlaps(tight[0].Box, tight[2].Box),
      "tight lines: no translation covers another");
Check(tight[1].Box.Height >= FakeText(80, tight[1].Size, tight[1].Box.Width).Height && tight[0].Box.Top == 0 && tight[2].Box.Top > 36,
      "a translation that needs more lines grows, and the lines below move down");
var roomy = Place([new(0, 0, 100, 20), new(0, 20, 300, 20)], [40, 10], 300);
Check(roomy[0].Box.Width > 100 && roomy[0].Box.Height == 20 && roomy[1].Box.Top == 20, "a long translation uses the free room to its right before growing");
var sideBySide = Place([new(0, 0, 100, 20), new(150, 0, 100, 20)], [40, 10], 400);
Check(sideBySide[0].Box.Right <= 150 && sideBySide[1].Box == new RectangleF(150, 0, 100, 20), "...but not past the block next to it");
var row = Place([new(0, 0, 100, 30), new(97, 5, 60, 20)], [10, 5], 400);
Check(row[1].Box.Top == 5 && !Overlaps(row[0].Box, row[1].Box), "pieces of a row whose boxes touch stay side by side");
var spaced = Place([new(22, 19, 272, 28), new(22, 55, 342, 26)], [20, 30], 400);
Check(spaced[0].Box == new RectangleF(22, 19, 272, 28) && spaced[1].Box == new RectangleF(22, 55, 342, 26), "text that fits does not move");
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
static string? ErrorOf(Func<Task> action)
{
    try { action().GetAwaiter().GetResult(); return null; }
    catch (TranslatorException e) { return e.Message; }
}
var cutOff = JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = "length", message = new { content = """{"groups":[{"ids":[1],"te""" } } } });
Check(ErrorOf(() => { Translator.Parse(cutOff, 1); return Task.CompletedTask; }) == "Too much text for one translation. Select a smaller area.", "answer cut off at max_tokens -> asks for a smaller area");

// Groq limits: how long to wait, and one automatic retry (fake HTTP replies, no network)
static HttpResponseMessage Reply(int code, string body = "", params (string Name, string Value)[] headers)
{
    var reply = new HttpResponseMessage((System.Net.HttpStatusCode)code) { Content = new StringContent(body) };
    foreach (var (name, value) in headers) reply.Headers.TryAddWithoutValidation(name, value);
    return reply;
}
Check(Translator.Duration("7.66s") == TimeSpan.FromSeconds(7.66) && Translator.Duration("2m59.5s") == TimeSpan.FromSeconds(179.5)
      && Translator.Duration("134ms") == TimeSpan.FromSeconds(0.134) && Translator.Duration("1h0m0s") == TimeSpan.FromHours(1)
      && Translator.Duration("soon") is null && Translator.Duration("") is null, "Groq durations (7.66s, 2m59.5s, 134ms, 1h0m0s) are read");
Check(Translator.RetryWait(Reply(429, "", ("retry-after", "7")).Headers) == TimeSpan.FromSeconds(7)
      && Translator.RetryWait(Reply(429, "", ("x-ratelimit-remaining-tokens", "0"), ("x-ratelimit-reset-tokens", "6.5s"),
                                              ("x-ratelimit-remaining-requests", "12"), ("x-ratelimit-reset-requests", "3m")).Headers) == TimeSpan.FromSeconds(6.5)
      && Translator.RetryWait(Reply(429).Headers) is null, "wait after a 429: retry-after, else the reset of the limit that ran out");
var translated = Envelope("""{"source_language":"English","groups":[{"ids":[1],"text":"Hola"}]}""");
var shortLimit = new Replies(() => Reply(429, "", ("retry-after", "0")), () => Reply(200, translated));
var waitNote = "";
var retried = await new Translator(new HttpClient(shortLimit)).TranslateAsync(["Hello"], "Spanish", null, "test-key", Translator.DefaultModel, CancellationToken.None, note => waitNote = note);
Check(retried.Groups[0].Text == "Hola" && shortLimit.Calls == 2 && waitNote.StartsWith("Groq's per-minute limit"), "a short 429 is retried once, and the user is told why");
var invalidJson = new Replies(() => Reply(400, """{"error":{"code":"json_validate_failed"}}"""), () => Reply(200, translated));
var again = await new Translator(new HttpClient(invalidJson)).TranslateAsync(["Hello"], "Spanish", null, "test-key", Translator.DefaultModel, CancellationToken.None);
Check(again.Groups.Count == 1 && invalidJson.Calls == 2, "a reply that failed Groq's JSON check is retried once");
var longLimit = new Replies(() => Reply(429, "", ("retry-after", "150")));
Check(ErrorOf(() => new Translator(new HttpClient(longLimit)).TranslateAsync(["Hello"], "Spanish", null, "test-key", Translator.DefaultModel, CancellationToken.None)) == "You reached Groq's free limit. Try again in 3 min."
      && longLimit.Calls == 1, "a long 429 is not retried, and says how long to wait");
var tooBig = new Replies(() => Reply(413));
Check(ErrorOf(() => new Translator(new HttpClient(tooBig)).TranslateAsync(["Hello"], "Spanish", null, "test-key", Translator.DefaultModel, CancellationToken.None)) == "Too much text for one translation. Select a smaller area.", "a request too large for Groq asks for a smaller area");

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
// One of the snips of the chat image (a third of 400 tried) where the OCR breaks "哈哈好啊，七点见" in two.
using (var chat = SkiaSharp.SKBitmap.Decode(Path.Combine(phase0, "test-images", "02_zh_hans_chat_dark.png")))
using (var padded = new SkiaSharp.SKBitmap(chat.Width + 20, chat.Height + 20))
using (var snip = new SkiaSharp.SKBitmap())
{
    using (var canvas = new SkiaSharp.SKCanvas(padded)) { canvas.Clear(chat.GetPixel(2, 2)); canvas.DrawBitmap(chat, 10, 10); }
    padded.ExtractSubset(snip, new SkiaSharp.SKRectI(9, 9, 377, 187));
    using var image = SkiaSharp.SKImage.FromBitmap(snip);
    using var png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
    var chatLines = ocr.Read(png.ToArray());
    Check(chatLines.Count == 3 && chatLines[2].Text == "哈哈好啊，七点见", "OCR chat snip that used to split a line in two: read as one line");
}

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

/// Fake HTTP: answers each request with the next reply and counts the calls.
sealed class Replies(params Func<HttpResponseMessage>[] replies) : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(replies[Calls++]());
}
